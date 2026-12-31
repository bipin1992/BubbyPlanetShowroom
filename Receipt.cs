using System;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Printing;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Linq;
using System.Windows.Forms;
using MySql.Data.MySqlClient;
using ZXing;
using ZXing.Common;
using ZXing.Windows.Compatibility;
using MySqlX.XDevAPI;
using System.Collections.Generic;
using Mysqlx.Crud;
using System.Transactions;

public class HoldBill
{
    public string Token { get; set; }
    public DateTime CreatedOn { get; set; }
    public List<HoldItem> Items { get; set; } = new();

    public bool RewardApplied { get; set; }

    public decimal RewardDiscountPercent { get; set; }

    public string Mobile { get; set; }

    public string FirstName { get; set; }

    public string Surname { get; set; }
    public string MembershipName { get; set; }
    public string CouponCode { get; set; }
}

public class HoldItem
{
    public string ItemCode { get; set; }

    public string ItemName { get; set; }

    public string Size { get; set; }

    public decimal Price { get; set; }

    public int Qty { get; set; }

    public decimal Discount { get; set; }

    public decimal AutoDiscount { get; set; }

    public decimal ManualDiscount { get; set; }

    public decimal RewardDiscount { get; set; }

    public decimal Gross { get; set; }

    public decimal Taxable { get; set; }

    public decimal GST { get; set; }

    public decimal Net { get; set; }

    public bool DiscountManual { get; set; }

    public decimal GSTPercent { get; set; }

    public int ItemId { get; set; }

    public string Color { get; set; }
}

namespace BubbyPlanetShowroom
{
    public class Receipt : UserControl
    {
        private PrintDocument printDocument = new PrintDocument();
        private const string StoreName = "Bubbyplanet";
        private const string StoreAddressLine1 = "Daudnagar Branch, Aurangabad";
        private const string StoreAddressLine2 = "Bihar - 824143";
        private const string StorePhone = "7870828400";
        private const string StoreEmail = "bubbyplanet@gmail.com";
        private const string StoreWebsite = "bubbyplanet.com";
        private static readonly Color ResetEnabledColor = Color.FromArgb(185, 28, 28);
        private static readonly Color PrintEnabledColor = Color.FromArgb(22, 163, 74);
        private static readonly Color DisabledButtonColor = Color.FromArgb(156, 163, 175);
        TextBox txtBarcode;
        //DataGridView dgvLeft;
        DataGridView dgvRight;
        DataGridView dgvDraft;
        Panel draftPanel;
        Label lblGrandTotal;
        Label lblBillSteps;
        ToolTip billStepsTip;
        Button btnPrint;
        Button btnReset;
        Button btnRetryDraft;
        Button btnClearDraft;
        ListBox lstHoldBills;
        private List<HoldBill> holdBills = new List<HoldBill>();

        private decimal rewardDiscountPercent = 0;
        private bool rewardApplied = false;
        private decimal rewardPurchaseAmount = 0;
        private string lastRewardMobile = "";
        private string lastRewardCheckMobile = "";
        private decimal lastRewardCheckGrandTotal = -1;
        private int? qtyBeforeEdit;
        private decimal? discountBeforeEdit;

        private decimal itemsGrandTotal = 0;
        private decimal appliedCouponDiscount = 0;
        private string appliedCouponCode = "";
        private bool specialPercentActive;
        private decimal specialCouponPercent;
        private bool couponApplyBusy;
        private bool couponNoticeOpen;

        private bool isLoadingHoldBill = false;
        private bool pendingResumeChecked = false;
        private int lastScanRowIndex = -1;
        private bool lastScanQtyOnly;
        private static readonly Color ScanNewRowColor = Color.FromArgb(167, 243, 208);
        private static readonly Color ScanQtyCellColor = Color.FromArgb(250, 204, 21);
        private static readonly Color ScanQtyRowTint = Color.FromArgb(254, 249, 195);
        private string currentMembership = "";
        private TextBox txtPaidAmount;
        private TextBox txtBillAmount;
        private TextBox txtCouponCode;
        private Label lblCoupon;
        private Label lblReturnAmount;
        private sealed class DraftScan
        {
            public DateTime Time { get; set; }
            public string Barcode { get; set; } = "";
            public string Reason { get; set; } = "";
        }

        private readonly BindingList<DraftScan> draftScans = new BindingList<DraftScan>();

        // Customer Controls
        TextBox txtName;
        TextBox txtMobile;
        Button btnCheckMobile;
        //Label lblMembership;
        TextBox txtSurname;
        Button btnUpdateCustomer;
        ComboBox cmbPaymentMethod;
        int currentCustomerId = 0;
        bool currentCustomerIsStaff = false;
        int lastOrderId = 0;
        Label lblCustomerStatus;

        decimal grandTotal = 0;
        decimal totaltaxableamount = 0;
        decimal totalgst = 0;
        bool hasShownRecalcDataError = false;
        private static bool DiscountDebugEnabled = false;

        private decimal Round2(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        private decimal ClampDiscount(decimal value)
        {
            if (value < 0)
                return 0;
            if (value > 100)
                return 100;
            return value;
        }

        private decimal GetCellDecimal(DataGridViewRow row, string columnName)
        {
            if (row?.Cells[columnName]?.Value == null)
                return 0;

            return decimal.TryParse(row.Cells[columnName].Value.ToString(), out decimal value)
                ? value
                : 0;
        }

        private decimal GetCellDecimal(DataGridViewRow row, int columnIndex)
        {
            if (row?.Cells[columnIndex]?.Value == null)
                return 0;

            return decimal.TryParse(row.Cells[columnIndex].Value.ToString(), out decimal value)
                ? value
                : 0;
        }

        private void SetDiscountBreakdown(
            DataGridViewRow row,
            decimal autoDiscount,
            decimal manualDiscount,
            decimal rewardDiscount)
        {
            autoDiscount = ClampDiscount(autoDiscount);
            manualDiscount = ClampDiscount(manualDiscount);
            rewardDiscount = ClampDiscount(rewardDiscount);

            row.Cells["Auto_Discount"].Value = autoDiscount;
            row.Cells["Manual_Discount"].Value = manualDiscount;
            row.Cells["Reward_Discount"].Value = rewardDiscount;
            row.Cells[1].Value = ClampDiscount(autoDiscount + manualDiscount + rewardDiscount);
        }

        private decimal RowRewardPercent(DataGridViewRow row)
        {
            if (IsManualDiscountRow(row))
                return 0m;
            if (rewardApplied)
                return rewardDiscountPercent;
            return GetCellDecimal(row, "Reward_Discount");
        }

        /// <summary>
        /// A typed sale discount stays at that percent. Reward and coupon do not move it.
        /// </summary>
        private void KeepSaleDiscountFixed(DataGridViewRow row)
        {
            decimal manual = ClampDiscount(GetCellDecimal(row, "Manual_Discount"));
            row.Cells["Auto_Discount"].Value = 0m;
            row.Cells["Manual_Discount"].Value = manual;
            row.Cells["Reward_Discount"].Value = 0m;
            row.Cells[1].Value = manual;
        }

        private bool IsManualDiscountRow(DataGridViewRow row)
        {
            object manualVal = row?.Cells["Discount_Manual"]?.Value ?? 0;
            bool flagged = manualVal is bool b
                ? b
                : manualVal?.ToString() == "1";
            // Zero is still a manual overwrite. Mall must not come back on that item.
            return flagged;
        }

        private void LstHoldBills_DoubleClick(object sender, EventArgs e)
        {
            int index = lstHoldBills.SelectedIndex;

            if (index < 0)
                return;

            HoldBill selectedBill = holdBills[index];

            LoadHoldBill(selectedBill);

            holdBills.RemoveAt(index);

            lstHoldBills.Items.RemoveAt(index);
        }

        private void BtnHoldBill_Click(object sender, EventArgs e)
        {
            if (dgvRight.Rows.Count == 0)
                return;

            HoldBill bill = new HoldBill();

            bill.Token = "H" + DateTime.Now.ToString("HHmmss");
            bill.CreatedOn = DateTime.Now;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                bill.Items.Add(new HoldItem
                {
                    ItemCode = row.Cells["Item_Code"].Value?.ToString(),

                    ItemName = row.Cells[0].Value?.ToString(),

                    Discount = GetCellDecimal(row, 1),

                    AutoDiscount = GetCellDecimal(row, "Auto_Discount"),

                    ManualDiscount = GetCellDecimal(row, "Manual_Discount"),

                    RewardDiscount = GetCellDecimal(row, "Reward_Discount"),

                    Size = row.Cells[2].Value?.ToString(),

                    Price = Convert.ToDecimal(row.Cells[3].Value),

                    Qty = Convert.ToInt32(row.Cells[4].Value),

                    Gross = Convert.ToDecimal(row.Cells[5].Value),

                    Taxable = Convert.ToDecimal(row.Cells[6].Value),

                    GST = Convert.ToDecimal(row.Cells[7].Value),

                    Net = Convert.ToDecimal(row.Cells[8].Value),

                    GSTPercent = Convert.ToDecimal(row.Cells["GSTPercent"].Value ?? 0),

                    ItemId = Convert.ToInt32(row.Cells["Item_Id"].Value ?? 0),

                    Color = row.Cells["Color"].Value?.ToString() ?? "",

                    DiscountManual = Convert.ToBoolean(row.Cells["Discount_Manual"].Value ?? false)
                });
            }

            bill.Mobile = txtMobile.Text.Trim();
            bill.FirstName = txtName.Text.Trim();
            bill.Surname = txtSurname.Text.Trim();

            bill.RewardApplied = rewardApplied;
            bill.RewardDiscountPercent = rewardDiscountPercent;
            bill.MembershipName = currentMembership;
            bill.CouponCode = CouponCalculations.NormalizeCode(txtCouponCode?.Text);

            holdBills.Add(bill);

            lstHoldBills.Items.Add(
                $"{bill.Token} ({bill.Items.Count} Items)"
            );

            ResetBill();
        }

        private void BtnResumeBill_Click(object sender, EventArgs e)
        {
            if (holdBills.Count == 0)
            {
                MessageBox.Show("No Hold Bills Found");
                return;
            }

            string msg = "";

            for (int i = 0; i < holdBills.Count; i++)
            {
                msg += $"{i + 1}. {holdBills[i].Token}\n";
            }

            string input =
                Microsoft.VisualBasic.Interaction.InputBox(
                    msg + "\nEnter Number");

            if (!int.TryParse(input, out int index))
                return;

            index--;

            if (index < 0 || index >= holdBills.Count)
                return;

            LoadHoldBill(holdBills[index]);

            holdBills.RemoveAt(index);

            if (index >= 0 && index < lstHoldBills.Items.Count)
                lstHoldBills.Items.RemoveAt(index);
        }

        private void LoadHoldBill(HoldBill bill)
        {
            try
            {
                isLoadingHoldBill = true;

                ResetBill();

                txtMobile.Text = bill.Mobile;
                txtName.Text = bill.FirstName;
                txtSurname.Text = bill.Surname;

                rewardApplied = bill.RewardApplied;
                rewardDiscountPercent = bill.RewardDiscountPercent;

                lastRewardMobile = bill.Mobile;
                currentMembership = bill.MembershipName;
                if (txtCouponCode != null)
                    txtCouponCode.Text = bill.CouponCode ?? "";

                foreach (var item in bill.Items)
                {
                    dgvRight.Rows.Add(
                        item.ItemName,
                        item.Discount,
                        item.Size,
                        item.Price,
                        item.Qty,
                        item.Gross,
                        item.Taxable,
                        item.GST,
                        item.Net,
                        item.GSTPercent,
                        item.ItemCode,
                        item.ItemId,
                        item.Color,
                        item.DiscountManual,
                        item.AutoDiscount,
                        item.ManualDiscount,
                        item.RewardDiscount
                    );
                }

                RecalculateTotals();
            }
            finally
            {
                isLoadingHoldBill = false;
            }

            // Re-check eligibility after hold resume (customer may have redeemed elsewhere).
            EnsureAppliedRewardStillEligible();
            if (rewardApplied)
            {
                if (!HasNormalRewardItem())
                    RemoveRewardDiscount();
                else
                    ApplyRewardDiscount();
            }

            ValidateEnteredCoupon(showMessage: false);
        }

        private void CalculateLineAmounts(
        decimal sellingPrice,
        decimal gstPercent,
        decimal discountPercent,
        int qty,
        out decimal subtotal,
        out decimal gstAmount,
        out decimal total)
        {
            if (discountPercent < 0)
                discountPercent = 0;
            if (discountPercent > 100)
                discountPercent = 100;
            if (gstPercent < 0)
                gstPercent = 0;
            if (qty < 0)
                qty = 0;

            // Discount on GST-inclusive selling price.
            decimal discountAmountPerUnit = (sellingPrice * discountPercent) / 100m;

            // Net amount remains GST inclusive, matching retail invoice practice.
            decimal netAmountPerUnit = sellingPrice - discountAmountPerUnit;
            total = Round2(netAmountPerUnit * qty);

            // Reverse-calculate taxable value from GST-inclusive net amount.
            subtotal = gstPercent <= 0
                ? total
                : Round2((total * 100m) / (100m + gstPercent));

            // GST amount = net amount - taxable value.
            gstAmount = Round2(total - subtotal);
        }

        public Receipt()
        {
            InitializeUI();
            printDocument.PrintPage += PrintDocument_PrintPage;
            btnPrint.Click += BtnPrint_Click;

            this.Load += (s, e) =>
            {
                BeginInvoke(new Action(() =>
                {
                    TryResumePendingSaleOnStartup();
                    txtBarcode.Focus();
                    txtBarcode.SelectAll();
                }));
            };

            this.VisibleChanged += (s, e) =>
            {
                if (this.Visible)
                {
                    BeginInvoke(new Action(() =>
                    {
                        txtBarcode.Focus();
                        txtBarcode.SelectAll();
                    }));
                }
            };
        }

        private void InitializeUI()
        {
            this.Dock = DockStyle.Fill;
            this.BackColor = Color.FromArgb(241, 245, 249);

            TableLayoutPanel mainLayout = new TableLayoutPanel();
            mainLayout.Dock = DockStyle.Fill;
            mainLayout.ColumnCount = 2;
            mainLayout.RowCount = 1;
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72F));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.Controls.Add(mainLayout);

            Panel centerPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = Color.FromArgb(241, 245, 249) };
            Panel rightPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = Color.FromArgb(241, 245, 249) };

            mainLayout.Controls.Add(centerPanel, 0, 0);
            mainLayout.Controls.Add(rightPanel, 1, 0);

            TableLayoutPanel barcodeActionPanel = new TableLayoutPanel();
            barcodeActionPanel.Dock = DockStyle.Top;
            barcodeActionPanel.Height = 75;
            barcodeActionPanel.Padding = new Padding(0, 0, 0, 6);
            barcodeActionPanel.BackColor = Color.Transparent;

            barcodeActionPanel.ColumnCount = 7;

            barcodeActionPanel.ColumnStyles.Clear();

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 210F));

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 110F));

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 110F));

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 170F));

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 150F));

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 150F));

            barcodeActionPanel.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 160F));

            txtBarcode = new TextBox();
            txtBarcode.Font = new Font("Segoe UI", 12, FontStyle.Regular);
            txtBarcode.BorderStyle = BorderStyle.FixedSingle;
            txtBarcode.BackColor = Color.White;
            txtBarcode.PlaceholderText = "Scan or enter barcode";
            txtBarcode.Dock = DockStyle.Fill;
            txtBarcode.Margin = new Padding(0, 0, 8, 0);
            txtBarcode.KeyDown += TxtBarcode_KeyDown;
            txtBarcode.Dock = DockStyle.Fill;

            txtBarcode.Margin =
    new Padding(0, 8, 8, 8);

            dgvRight = new DataGridView();
            dgvRight.Dock = DockStyle.Fill;
            dgvRight.AllowUserToAddRows = false;
            dgvRight.AllowUserToDeleteRows = true;
            dgvRight.AllowUserToResizeRows = false;
            dgvRight.RowHeadersVisible = false;
            dgvRight.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvRight.MultiSelect = false;
            dgvRight.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvRight.ScrollBars = ScrollBars.Vertical;
            dgvRight.BackgroundColor = Color.White;
            dgvRight.BorderStyle = BorderStyle.FixedSingle;
            dgvRight.GridColor = Color.Gainsboro;
            dgvRight.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            dgvRight.RowTemplate.Height = 32;
            dgvRight.ColumnHeadersHeight = 36;
            dgvRight.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            dgvRight.ColumnCount = 9;
            dgvRight.Columns[0].Name = "Item Name";

            dgvRight.Columns[1].Name = "Discount %";
            dgvRight.Columns[1].ReadOnly = false;

            dgvRight.Columns[2].Name = "Size";

            dgvRight.Columns[3].Name = "Price";

            dgvRight.Columns[4].Name = "Qty";
            dgvRight.Columns[4].ReadOnly = false;

            dgvRight.Columns[5].Name = "Gross";
            dgvRight.Columns[5].ReadOnly = true;

            dgvRight.Columns[6].Name = "Taxable";
            dgvRight.Columns[6].ReadOnly = true;

            dgvRight.Columns[7].Name = "GST";
            dgvRight.Columns[7].ReadOnly = true;

            dgvRight.Columns[8].Name = "Net";
            dgvRight.Columns[8].ReadOnly = true;

            dgvRight.Columns[0].FillWeight = 42;
            dgvRight.Columns[1].FillWeight = 6;
            dgvRight.Columns[2].FillWeight = 6;
            dgvRight.Columns[3].FillWeight = 6;
            dgvRight.Columns[4].FillWeight = 6;
            dgvRight.Columns[5].FillWeight = 6; // Gross
            dgvRight.Columns[6].FillWeight = 6; // Taxable
            dgvRight.Columns[7].FillWeight = 6;  // GST
            dgvRight.Columns[8].FillWeight = 10; // Net

            dgvRight.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            dgvRight.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            dgvRight.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvRight.EnableHeadersVisualStyles = false;
            dgvRight.DefaultCellStyle.Font = new Font("Segoe UI", 9);
            dgvRight.DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 234, 254);
            dgvRight.DefaultCellStyle.SelectionForeColor = Color.Black;
            dgvRight.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            dgvRight.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            // Hidden column for GST percentage
            dgvRight.Columns.Add("GSTPercent", "GSTPercent");
            dgvRight.Columns["GSTPercent"].Visible = false;
            // hidden column for Item Code (for stock update) 
            dgvRight.Columns.Add("Item_Code", "Item_Code");
            dgvRight.Columns["Item_Code"].Visible = false;
            // hidden column for item id (for exact order detail save)
            dgvRight.Columns.Add("Item_Id", "Item_Id");
            dgvRight.Columns["Item_Id"].Visible = false;
            // hidden column for color (for variant-level print clarity)
            dgvRight.Columns.Add("Color", "Color");
            dgvRight.Columns["Color"].Visible = false;

            // hidden column to track if discount was manually edited by user (1=true,0=false)
            dgvRight.Columns.Add("Discount_Manual", "Discount_Manual");
            dgvRight.Columns["Discount_Manual"].Visible = false;
            dgvRight.Columns.Add("Auto_Discount", "Auto_Discount");
            dgvRight.Columns["Auto_Discount"].Visible = false;
            dgvRight.Columns.Add("Manual_Discount", "Manual_Discount");
            dgvRight.Columns["Manual_Discount"].Visible = false;
            dgvRight.Columns.Add("Reward_Discount", "Reward_Discount");
            dgvRight.Columns["Reward_Discount"].Visible = false;

            dgvRight.Columns.Add("Coupon_Off", "Coupon");
            dgvRight.Columns["Coupon_Off"].Visible = false;

            btnReset = new Button();
            btnReset.Text = "Reset Bill";
            btnReset.Dock = DockStyle.None;
            btnReset.Height = 35;
            btnReset.Width = 100;
            btnReset.Text = "Reset Bill";
            btnReset.FlatStyle = FlatStyle.Flat;
            btnReset.FlatAppearance.BorderSize = 0;
            btnReset.BackColor = ResetEnabledColor;
            btnReset.ForeColor = Color.White;
            btnReset.Enabled = false;
            btnReset.Click += BtnReset_Click;

            btnReset.Margin = new Padding(0, 8, 8, 8);

            lblGrandTotal = new Label();
            lblGrandTotal.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            lblGrandTotal.Text = "Grand Total: 0.00";
            lblGrandTotal.Dock = DockStyle.Fill;
            lblGrandTotal.BackColor = Color.FromArgb(15, 23, 42);
            lblGrandTotal.ForeColor = Color.White;
            lblGrandTotal.TextAlign = ContentAlignment.MiddleLeft;
            lblGrandTotal.Padding = new Padding(12, 0, 8, 0);

            lblBillSteps = new Label();
            lblBillSteps.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            lblBillSteps.Dock = DockStyle.Fill;
            lblBillSteps.BackColor = Color.FromArgb(15, 23, 42);
            lblBillSteps.ForeColor = Color.FromArgb(226, 232, 240);
            lblBillSteps.TextAlign = ContentAlignment.MiddleLeft;
            lblBillSteps.AutoEllipsis = true;
            lblBillSteps.Padding = new Padding(4, 0, 12, 0);
            billStepsTip = new ToolTip();

            btnPrint = new Button();
            btnPrint.Text = "Print Bill";
            btnPrint.Width = 100;
            btnPrint.Height = 35;
            btnPrint.FlatStyle = FlatStyle.Flat;
            btnPrint.FlatAppearance.BorderSize = 0;
            btnPrint.BackColor = PrintEnabledColor;
            btnPrint.ForeColor = Color.White;
            btnPrint.Enabled = false;

            btnPrint.Margin = new Padding(0, 8, 8, 8);


            // ===== Paid Panel =====
            TableLayoutPanel paidPanel = new TableLayoutPanel();
            paidPanel.Dock = DockStyle.Fill;
            paidPanel.RowCount = 2;
            paidPanel.ColumnCount = 1;

            paidPanel.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 20));

            paidPanel.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 40));

            Label lblPaid = new Label();
            lblPaid.Text = "Paid Amount";
            lblPaid.Dock = DockStyle.Fill;
            lblPaid.Font = new Font("Segoe UI", 9, FontStyle.Bold);

            txtPaidAmount = new TextBox();
            txtPaidAmount.Dock = DockStyle.Fill;
            txtPaidAmount.Font = new Font("Segoe UI", 11);
            txtPaidAmount.TextAlign = HorizontalAlignment.Right;

            paidPanel.Controls.Add(lblPaid, 0, 0);
            paidPanel.Controls.Add(txtPaidAmount, 0, 1);


            // ===== Bill Panel =====
            TableLayoutPanel billPanel = new TableLayoutPanel();
            billPanel.Dock = DockStyle.Fill;
            billPanel.RowCount = 2;
            billPanel.ColumnCount = 1;

            billPanel.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 20));

            billPanel.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 40));

            Label lblBill = new Label();
            lblBill.Text = "Bill Amount";
            lblBill.Dock = DockStyle.Fill;
            lblBill.Font = new Font("Segoe UI", 9, FontStyle.Bold);

            txtBillAmount = new TextBox();
            txtBillAmount.Dock = DockStyle.Fill;
            txtBillAmount.Font = new Font("Segoe UI", 11);
            txtBillAmount.ReadOnly = true;
            txtBillAmount.BackColor = Color.WhiteSmoke;
            txtBillAmount.TextAlign = HorizontalAlignment.Right;
            txtBillAmount.ReadOnly = true;

            billPanel.Controls.Add(lblBill, 0, 0);
            billPanel.Controls.Add(txtBillAmount, 0, 1);


            TableLayoutPanel couponPanel = new TableLayoutPanel();
            couponPanel.Dock = DockStyle.Fill;
            couponPanel.RowCount = 2;
            couponPanel.ColumnCount = 1;
            couponPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            couponPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            lblCoupon = new Label();
            lblCoupon.Text = "Coupon";
            lblCoupon.Dock = DockStyle.Fill;
            lblCoupon.Font = new Font("Segoe UI", 9, FontStyle.Bold);

            txtCouponCode = new TextBox();
            txtCouponCode.Dock = DockStyle.Fill;
            txtCouponCode.Font = new Font("Segoe UI", 11);
            txtCouponCode.PlaceholderText = "Code";
            txtCouponCode.Margin = new Padding(0, 0, 8, 0);
            txtCouponCode.Leave += (_, _) =>
            {
                if (couponNoticeOpen)
                    return;
                couponNoticeOpen = true;
                try
                {
                    ValidateEnteredCoupon(showMessage: true);
                }
                finally
                {
                    couponNoticeOpen = false;
                }
            };
            txtCouponCode.KeyDown += TxtCouponCode_KeyDown;

            couponPanel.Controls.Add(lblCoupon, 0, 0);
            couponPanel.Controls.Add(txtCouponCode, 0, 1);


            // ===== Return Panel =====
            // ===== Return Panel =====
            Panel pnlReturn = new Panel();
            pnlReturn.Dock = DockStyle.Fill;
            pnlReturn.BackColor = Color.White;
            pnlReturn.BorderStyle = BorderStyle.FixedSingle;
            pnlReturn.Padding = new Padding(3);

            Label lblReturnTitle = new Label();
            lblReturnTitle.Text = "Return";
            lblReturnTitle.Dock = DockStyle.Top;
            lblReturnTitle.Height = 16;
            lblReturnTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblReturnTitle.Font = new Font("Segoe UI", 8, FontStyle.Bold);

            lblReturnAmount = new Label();
            lblReturnAmount.Text = "₹0.00";
            lblReturnAmount.Dock = DockStyle.Fill;
            lblReturnAmount.TextAlign = ContentAlignment.MiddleCenter;
            lblReturnAmount.Font = new Font("Segoe UI", 11, FontStyle.Bold);
            lblReturnAmount.ForeColor = Color.FromArgb(22, 163, 74);
            lblReturnAmount.Height = 10;

            pnlReturn.Controls.Add(lblReturnAmount);
            pnlReturn.Controls.Add(lblReturnTitle);


            // ===== Button Styling =====

            btnReset.Font = new Font("Segoe UI", 10, FontStyle.Regular);
            btnPrint.Font = new Font("Segoe UI", 10, FontStyle.Regular);


            // ===== Add Controls =====
            barcodeActionPanel.Controls.Add(txtBarcode, 0, 0);
            barcodeActionPanel.Controls.Add(btnReset, 1, 0);
            barcodeActionPanel.Controls.Add(btnPrint, 2, 0);
            barcodeActionPanel.Controls.Add(couponPanel, 3, 0);
            barcodeActionPanel.Controls.Add(paidPanel, 4, 0);
            barcodeActionPanel.Controls.Add(billPanel, 5, 0);
            barcodeActionPanel.Controls.Add(pnlReturn, 6, 0);


            Panel draftPanel = new Panel();
            this.draftPanel = draftPanel;
            draftPanel.Dock = DockStyle.Top;
            draftPanel.Height = 130;
            draftPanel.Padding = new Padding(0, 0, 0, 6);
            draftPanel.BackColor = Color.Transparent;

            TableLayoutPanel draftLayout = new TableLayoutPanel();
            draftLayout.Dock = DockStyle.Fill;
            draftLayout.ColumnCount = 1;
            draftLayout.RowCount = 2;
            draftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            draftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Panel draftHeader = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(15, 23, 42),
                Height = 36
            };
            Label lblDraft = new Label
            {
                Text = "Draft (Not Added Items)",
                ForeColor = Color.White,
                Dock = DockStyle.Left,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                Width = 220,
            };

            btnRetryDraft = new Button
            {
                Text = "Retry Selected",
                Dock = DockStyle.Right,
                Width = 120,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 64, 175),
                ForeColor = Color.White
            };
            btnRetryDraft.Height = 30;
            btnRetryDraft.FlatAppearance.BorderSize = 0;
            btnRetryDraft.Click += (s, e) => RetrySelectedDraft();

            btnClearDraft = new Button
            {
                Text = "Clear Draft",
                Dock = DockStyle.Right,
                Width = 100,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(100, 116, 139),
                ForeColor = Color.White
            };
            btnClearDraft.Height = 30;
            btnClearDraft.FlatAppearance.BorderSize = 0;
            btnClearDraft.Click += (s, e) =>
            {
                draftScans.Clear();
                UpdateDraftVisibility();
            };

            draftHeader.Controls.Add(btnRetryDraft);
            draftHeader.Controls.Add(btnClearDraft);
            draftHeader.Controls.Add(lblDraft);

            dgvDraft = new DataGridView();
            dgvDraft.Dock = DockStyle.Fill;
            dgvDraft.AllowUserToAddRows = false;
            dgvDraft.AllowUserToDeleteRows = false;
            dgvDraft.AllowUserToResizeRows = false;
            dgvDraft.ReadOnly = true;
            dgvDraft.RowHeadersVisible = false;
            dgvDraft.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvDraft.MultiSelect = false;
            dgvDraft.AutoGenerateColumns = false;
            dgvDraft.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvDraft.BackgroundColor = Color.White;
            dgvDraft.BorderStyle = BorderStyle.FixedSingle;
            dgvDraft.ColumnHeadersHeight = 28;
            dgvDraft.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

            dgvDraft.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Time", HeaderText = "Time", FillWeight = 20 });
            dgvDraft.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Barcode", HeaderText = "Barcode", FillWeight = 35 });
            dgvDraft.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Reason", HeaderText = "Reason", FillWeight = 45 });
            dgvDraft.DataSource = draftScans;
            dgvDraft.CellDoubleClick += (s, e) => RetrySelectedDraft();

            draftLayout.Controls.Add(draftHeader, 0, 0);
            draftLayout.Controls.Add(dgvDraft, 0, 1);
            draftPanel.Controls.Add(draftLayout);

            draftScans.ListChanged += (s, e) => UpdateDraftVisibility();
            UpdateDraftVisibility();

            Panel totalsPanel = new Panel();
            totalsPanel.Dock = DockStyle.Bottom;
            totalsPanel.Height = 48;
            totalsPanel.Padding = new Padding(0);
            totalsPanel.BackColor = Color.FromArgb(15, 23, 42);

            TableLayoutPanel totalsLayout = new TableLayoutPanel();
            totalsLayout.Dock = DockStyle.Fill;
            totalsLayout.ColumnCount = 2;
            totalsLayout.RowCount = 1;
            totalsLayout.Margin = new Padding(0);
            totalsLayout.Padding = new Padding(0);
            totalsLayout.BackColor = Color.FromArgb(15, 23, 42);
            totalsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250F));
            totalsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            totalsLayout.Controls.Add(lblGrandTotal, 0, 0);
            totalsLayout.Controls.Add(lblBillSteps, 1, 0);

            totalsPanel.Controls.Add(totalsLayout);

            centerPanel.Controls.Add(dgvRight);
            centerPanel.Controls.Add(draftPanel);
            centerPanel.Controls.Add(barcodeActionPanel);
            centerPanel.Controls.Add(totalsPanel);

            TableLayoutPanel customerLayout = new TableLayoutPanel();
            customerLayout.Dock = DockStyle.Top;
            customerLayout.AutoSize = true;
            customerLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            customerLayout.ColumnCount = 1;
            customerLayout.RowCount = 14;
            customerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            customerLayout.Padding = new Padding(14);
            customerLayout.BackColor = Color.White;

            Label lblMobile = new Label();
            lblMobile.Text = "Mobile Number";
            lblMobile.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            lblMobile.Dock = DockStyle.Fill;
            lblMobile.Margin = new Padding(0, 2, 0, 6);

            TableLayoutPanel mobileLayout = new TableLayoutPanel();
            mobileLayout.Dock = DockStyle.Top;
            mobileLayout.AutoSize = true;
            mobileLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            mobileLayout.ColumnCount = 2;
            mobileLayout.RowCount = 1;
            mobileLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            mobileLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92F));
            mobileLayout.Padding = new Padding(0);
            mobileLayout.Margin = new Padding(0, 2, 0, 0);

            txtMobile = new TextBox();
            txtMobile.Dock = DockStyle.Fill;
            txtMobile.Width = 200;
            txtMobile.Height = 34;
            txtMobile.Margin = new Padding(0);
            txtMobile.MaxLength = 10;
            txtMobile.KeyDown += TxtMobileSearch_KeyDown;
            txtMobile.KeyPress += TxtMobile_KeyPress;
            txtMobile.TextChanged += TxtMobile_TextChanged;
            txtMobile.Validating += TxtMobile_Validating;

            btnCheckMobile = new Button();
            btnCheckMobile.Text = "Check";
            btnCheckMobile.Dock = DockStyle.Top;
            btnCheckMobile.Height = 34;
            btnCheckMobile.Margin = new Padding(8, 0, 0, 0);
            btnCheckMobile.FlatStyle = FlatStyle.Flat;
            btnCheckMobile.FlatAppearance.BorderSize = 0;
            btnCheckMobile.BackColor = Color.FromArgb(30, 64, 175);
            btnCheckMobile.ForeColor = Color.White;
            btnCheckMobile.Cursor = Cursors.Hand;
            btnCheckMobile.Click += BtnCheckMobile_Click;

            mobileLayout.Controls.Add(txtMobile, 0, 0);
            mobileLayout.Controls.Add(btnCheckMobile, 1, 0);

            Label lblFirst = new Label();
            lblFirst.Text = "First Name";
            lblFirst.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            lblFirst.Dock = DockStyle.Fill;
            lblFirst.Margin = new Padding(0, 12, 0, 6);

            txtName = new TextBox();
            txtName.Dock = DockStyle.Top;
            txtName.Height = 34;
            txtName.Margin = new Padding(0);

            Label lblSurname = new Label();
            lblSurname.Text = "Surname";
            lblSurname.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            lblSurname.Dock = DockStyle.Fill;
            lblSurname.Margin = new Padding(0, 12, 0, 6);

            txtSurname = new TextBox();
            txtSurname.Dock = DockStyle.Top;
            txtSurname.Height = 34;
            txtSurname.Margin = new Padding(0);

            btnUpdateCustomer = new Button();
            btnUpdateCustomer.Text = "Update Customer";
            btnUpdateCustomer.Dock = DockStyle.Top;
            btnUpdateCustomer.Height = 38;
            btnUpdateCustomer.BackColor = Color.FromArgb(30, 64, 175);
            btnUpdateCustomer.ForeColor = Color.White;
            btnUpdateCustomer.FlatStyle = FlatStyle.Flat;
            btnUpdateCustomer.FlatAppearance.BorderSize = 0;
            btnUpdateCustomer.Margin = new Padding(0, 14, 0, 0);
            btnUpdateCustomer.Click += BtnUpdateCustomer_Click;

            Label lblPaymentMethod = new Label();
            lblPaymentMethod.Text = "Payment Method";
            lblPaymentMethod.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            lblPaymentMethod.Dock = DockStyle.Fill;
            lblPaymentMethod.Margin = new Padding(0, 12, 0, 6);

            cmbPaymentMethod = new ComboBox();
            cmbPaymentMethod.Dock = DockStyle.Top;
            cmbPaymentMethod.Height = 34;
            cmbPaymentMethod.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbPaymentMethod.Items.AddRange(new object[]
            {
                "",
                "Cash",
                "Online"
            });
            cmbPaymentMethod.SelectedIndex = 0;

            lblCustomerStatus = new Label();
            lblCustomerStatus.Text = "";
            lblCustomerStatus.AutoSize = true;
            lblCustomerStatus.ForeColor = Color.Green;
            lblCustomerStatus.Margin = new Padding(0, 4, 0, 4);

            customerLayout.Controls.Add(lblMobile, 0, 0);
            customerLayout.Controls.Add(mobileLayout, 0, 1);
            customerLayout.Controls.Add(lblCustomerStatus, 0, 2);
            customerLayout.Controls.Add(lblFirst, 0, 3);
            customerLayout.Controls.Add(txtName, 0, 4);
            customerLayout.Controls.Add(lblSurname, 0, 5);
            customerLayout.Controls.Add(txtSurname, 0, 6);

            customerLayout.Controls.Add(new Panel { Height = 10, Dock = DockStyle.Top, BackColor = Color.Transparent }, 0, 6);
            customerLayout.Controls.Add(btnUpdateCustomer, 0, 7);
            customerLayout.Controls.Add(lblPaymentMethod, 0, 8);
            customerLayout.Controls.Add(cmbPaymentMethod, 0, 9);
            

            Label lblHoldSection = new Label();
            lblHoldSection.Text = "Hold Bills";
            lblHoldSection.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            lblHoldSection.Dock = DockStyle.Fill;
            lblHoldSection.Margin = new Padding(0, 12, 0, 6);

            Button btnHoldBill = new Button();
            btnHoldBill.Text = "Hold Current Bill";
            btnHoldBill.Height = 38;
            btnHoldBill.Dock = DockStyle.Top;
            btnHoldBill.BackColor = Color.DarkOrange;
            btnHoldBill.ForeColor = Color.White;
            btnHoldBill.FlatStyle = FlatStyle.Flat;
            btnHoldBill.Click += BtnHoldBill_Click;

            Button btnViewHoldBills = new Button();
            btnViewHoldBills.Text = "View Hold Bills";
            btnViewHoldBills.Height = 38;
            btnViewHoldBills.Dock = DockStyle.Top;
            btnViewHoldBills.Margin = new Padding(0, 8, 0, 0);
            btnViewHoldBills.BackColor = Color.SteelBlue;
            btnViewHoldBills.ForeColor = Color.White;
            btnViewHoldBills.FlatStyle = FlatStyle.Flat;
            btnViewHoldBills.Click += BtnResumeBill_Click;

            customerLayout.Controls.Add(lblHoldSection, 0, 10);
            customerLayout.Controls.Add(btnHoldBill, 0, 11);
            customerLayout.Controls.Add(btnViewHoldBills, 0, 12);

            rightPanel.Controls.Add(customerLayout);

            lstHoldBills = new ListBox();
            lstHoldBills.Dock = DockStyle.Bottom;
            lstHoldBills.Height = 150;

            lstHoldBills.DoubleClick += LstHoldBills_DoubleClick;

            rightPanel.Controls.Add(lstHoldBills);

            dgvRight.CellBeginEdit += DgvRight_CellBeginEdit;
            dgvRight.CellParsing += DgvRight_CellParsing;
            dgvRight.CellEndEdit += DgvRight_CellEndEdit;
            dgvRight.UserDeletedRow += (_, _) => MaybeCheckRewardDiscount();
            dgvRight.CellFormatting += DgvRight_LastScanCellFormatting;
            dgvRight.RowsAdded += (s, e) => UpdateActionButtonsState();
            dgvRight.RowsRemoved += (s, e) =>
            {
                if (lastScanRowIndex >= dgvRight.Rows.Count)
                    lastScanRowIndex = -1;
                UpdateActionButtonsState();
                // Delete key removes rows without CellEndEdit — must refresh totals
                // or saved/printed grand_total stays stale (overcharge).
                if (!isLoadingHoldBill)
                {
                    RecalculateTotals();
                    EnsureAppliedRewardStillEligible();
                }
            };
            UpdateActionButtonsState();
            txtPaidAmount.TextChanged += (s, e) => CalculateReturnAmount();

            txtBarcode.Margin = new Padding(0, 10, 8, 10);

            btnReset.Margin = new Padding(0, 10, 8, 10);
            btnPrint.Margin = new Padding(0, 10, 8, 10);
            if (txtCouponCode != null)
                txtCouponCode.Margin = new Padding(0, 0, 8, 8);
        }

        private void CalculateReturnAmount()
        {
            decimal paid = 0;

            decimal.TryParse(txtPaidAmount.Text, out paid);

            txtBillAmount.Text = grandTotal.ToString("0.00");

            decimal balance = paid - grandTotal;

            if (balance >= 0)
            {
                lblReturnAmount.ForeColor = Color.Green;
                lblReturnAmount.Text = "₹" + balance.ToString("N2");
            }
            else
            {
                lblReturnAmount.ForeColor = Color.Red;
                lblReturnAmount.Text = "-₹" + Math.Abs(balance).ToString("N2");
            }
        }

        private void TxtMobile_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        private void TxtMobile_TextChanged(object sender, EventArgs e)
        {
            if (isLoadingHoldBill)
                return;

            string original = txtMobile.Text;
            string digitsOnly = new string(original.Where(char.IsDigit).Take(10).ToArray());

            if (original != digitsOnly)
            {
                int cursor = txtMobile.SelectionStart;
                txtMobile.Text = digitsOnly;
                txtMobile.SelectionStart = Math.Min(cursor, txtMobile.Text.Length);
            }

            // Reward remove if mobile changed
            string currentMobile = txtMobile.Text.Trim();

            if (rewardApplied &&
                !string.IsNullOrWhiteSpace(lastRewardMobile) &&
                currentMobile != lastRewardMobile)
            {
                RemoveRewardDiscount();

                lastRewardMobile = "";
                lastRewardCheckMobile = "";
                lastRewardCheckGrandTotal = -1;
            }

            if (txtMobile.Text.Length == 10)
            {
                LoadCustomerByMobile(txtMobile.Text.Trim());
                RefreshAutoDiscountsForCurrentCustomer();

                MaybeCheckRewardDiscount();
            }
            else
            {
                lblCustomerStatus.Text = "";
                currentCustomerId = 0;
                currentCustomerIsStaff = false;

                // Agar mobile clear kar diya gaya hai
                if (rewardApplied)
                {
                    RemoveRewardDiscount();
                    lastRewardMobile = "";
                }

                lastRewardCheckMobile = "";
                lastRewardCheckGrandTotal = -1;
            }

            if (!string.IsNullOrWhiteSpace(txtCouponCode?.Text))
                RefreshCouponHint();
        }

        private void MaybeCheckRewardDiscount()
        {
            if (isLoadingHoldBill || rewardApplied)
                return;

            string mobile = txtMobile.Text.Trim();
            if (!IsValidMobile(mobile) || itemsGrandTotal <= 0)
                return;

            if (lastRewardCheckMobile == mobile &&
                lastRewardCheckGrandTotal == itemsGrandTotal)
                return;

            if (CheckRewardDiscount())
            {
                lastRewardCheckMobile = mobile;
                lastRewardCheckGrandTotal = itemsGrandTotal;
            }
        }

        private bool TryGetRewardCustomerInfo(
            MySqlConnection conn,
            string mobile,
            out int customerId,
            out int rewardLastOrderId)
        {
            customerId = 0;
            rewardLastOrderId = 0;

            using (MySqlCommand customerCmd =
                new MySqlCommand(@"
                SELECT
                    id,
                    IFNULL(reward_last_order_id,0) AS reward_last_order_id
                FROM inv_customers
                WHERE phone=@phone
                LIMIT 1",
                conn))
            {
                customerCmd.Parameters.AddWithValue("@phone", mobile);

                using (MySqlDataReader reader = customerCmd.ExecuteReader())
                {
                    if (!reader.Read())
                        return false;

                    customerId = Convert.ToInt32(reader["id"]);
                    rewardLastOrderId =
                        Convert.ToInt32(reader["reward_last_order_id"]);
                    return true;
                }
            }
        }

        private decimal GetPreviousRewardPurchase(
            MySqlConnection conn,
            string mobile,
            int rewardLastOrderId)
        {
            if (string.IsNullOrWhiteSpace(mobile))
                return 0;

            DB.EnsureSpecialCustomerSchema(conn);

            MySqlCommand cmd =
                new MySqlCommand(@"
                    SELECT IFNULL(SUM(o.grand_total), 0)
                    FROM inv_orders o
                    INNER JOIN inv_customers c ON c.id = o.customer_id
                    WHERE c.phone = @phone
                      AND o.id > @lastRewardOrderId",
                conn);

            cmd.Parameters.AddWithValue("@phone", mobile.Trim());
            cmd.Parameters.AddWithValue("@lastRewardOrderId", rewardLastOrderId);

            decimal bills = Round2(Convert.ToDecimal(cmd.ExecuteScalar()));
            decimal adjust = 0;
            using (MySqlCommand adjustCmd = new MySqlCommand(@"
                    SELECT IFNULL(reward_return_adjust, 0)
                    FROM inv_customers
                    WHERE phone=@phone
                    LIMIT 1", conn))
            {
                adjustCmd.Parameters.AddWithValue("@phone", mobile.Trim());
                object? stored = adjustCmd.ExecuteScalar();
                if (stored != null && stored != DBNull.Value)
                    adjust = Convert.ToDecimal(stored);
            }

            return Round2(bills + adjust);
        }

        private decimal GetCurrentBillBeforeReward()
        {
            if (rewardApplied)
                return CalculateCurrentBillWithReward(0);

            return itemsGrandTotal > 0
                ? itemsGrandTotal
                : CalculateCurrentBillWithReward(0);
        }

        private decimal CalculateCurrentBillWithReward(decimal rewardDiscount)
        {
            decimal currentTotal = 0;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !int.TryParse(row.Cells[4].Value?.ToString(), out int qty) ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    continue;
                }

                decimal discount;
                if (IsManualDiscountRow(row))
                {
                    discount = ClampDiscount(GetCellDecimal(row, "Manual_Discount"));
                }
                else
                {
                    discount =
                        ClampDiscount(
                            GetCellDecimal(row, "Auto_Discount") +
                            rewardDiscount);
                }

                CalculateLineAmounts(
                    price,
                    gstPercent,
                    discount,
                    qty,
                    out _,
                    out _,
                    out decimal lineTotal);

                currentTotal += lineTotal;
            }

            return Round2(currentTotal);
        }

        private bool TryGetRewardRule(
            MySqlConnection conn,
            decimal amount,
            out string membershipName,
            out decimal discountPercent,
            out decimal minPurchase)
        {
            membershipName = "";
            discountPercent = 0;
            minPurchase = 0;

            MySqlCommand cmd =
                new MySqlCommand(@"
                    SELECT discount_percent,
                           min_purchase,
                           membership_name
                    FROM inv_reward_discount_rules
                    WHERE min_purchase <= @amt
                    AND is_active = 1
                    ORDER BY min_purchase DESC
                    LIMIT 1", conn);

            cmd.Parameters.AddWithValue("@amt", amount);

            using (var reader = cmd.ExecuteReader())
            {
                if (!reader.Read())
                    return false;

                discountPercent =
                    Convert.ToDecimal(reader["discount_percent"]);
                minPurchase =
                    Convert.ToDecimal(reader["min_purchase"]);
                membershipName = ReceiptCalculations.FormatMembershipLabel(
                    reader["membership_name"]?.ToString(),
                    minPurchase,
                    discountPercent);

                return discountPercent > 0;
            }
        }

        private void EnsureAppliedRewardStillEligible()
        {
            if (isLoadingHoldBill || !rewardApplied)
                return;

            // Qty 0 removes the line. Sale-only bills do not use the reward,
            // so it stays available for a later bill.
            if (!HasNormalRewardItem())
            {
                RemoveRewardDiscount();
                return;
            }

            string mobile = txtMobile.Text.Trim();
            if (!IsValidMobile(mobile))
            {
                RemoveRewardDiscount();
                return;
            }

            try
            {
                using (MySqlConnection conn = DB.GetConnection())
                {
                    conn.Open();

                    TryGetRewardCustomerInfo(
                        conn,
                        mobile,
                        out int customerId,
                        out int rewardLastOrderId);

                    decimal previousPurchase =
                        GetPreviousRewardPurchase(
                            conn,
                            mobile,
                            rewardLastOrderId);

                    decimal currentBill =
                        GetCurrentBillBeforeReward();
                    decimal eligiblePurchase =
                        ReturnCalculations.EligibleRewardPurchase(
                            previousPurchase,
                            currentBill);

                    if (currentBill <= 0 ||
                        !TryGetRewardRule(
                            conn,
                            eligiblePurchase,
                            out _,
                            out decimal eligibleRewardDiscount,
                            out _) ||
                        eligibleRewardDiscount != rewardDiscountPercent)
                    {
                        rewardPurchaseAmount = eligiblePurchase;
                        RemoveRewardDiscount();
                        return;
                    }

                    rewardPurchaseAmount = eligiblePurchase;
                }
            }
            catch
            {
            }
        }

        private bool CheckRewardDiscount()
        {
            try
            {
                string mobile = txtMobile.Text.Trim();
                if (!IsValidMobile(mobile))
                    return false;

                using (MySqlConnection conn = DB.GetConnection())
                {
                    conn.Open();

                    int rewardLastOrderId = 0;
                    TryGetRewardCustomerInfo(
                        conn,
                        mobile,
                        out _,
                        out rewardLastOrderId);

                    return CalculateRewardDiscount(
                        conn,
                        mobile,
                        rewardLastOrderId);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
                return false;
            }
        }

        private bool CalculateRewardDiscount(
            MySqlConnection conn,
            string mobile,
            int rewardLastOrderId)
        {
            decimal previousPurchase =
                GetPreviousRewardPurchase(conn, mobile, rewardLastOrderId);
            decimal currentBill = GetCurrentBillBeforeReward();
            decimal eligiblePurchase =
                ReturnCalculations.EligibleRewardPurchase(previousPurchase, currentBill);

            if (currentBill <= 0)
                return false;

            if (!TryGetRewardRule(
                    conn,
                    eligiblePurchase,
                    out string membershipName,
                    out decimal rewardDiscount,
                    out _))
            {
                return false;
            }

            currentMembership = membershipName;
            rewardPurchaseAmount = eligiblePurchase;

            AskRewardRedemption(
                rewardDiscount,
                previousPurchase,
                currentBill,
                eligiblePurchase);
            return true;
        }

        private void RemoveRewardDiscount()
        {
            if (rewardDiscountPercent <= 0)
                return;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                if (SpecialPercentOwnsLines())
                {
                    if (IsManualDiscountRow(row))
                    {
                        KeepSaleDiscountFixed(row);
                        continue;
                    }

                    row.Cells["Reward_Discount"].Value = 0m;
                    row.Cells[1].Value = specialCouponPercent;
                    continue;
                }

                if (IsManualDiscountRow(row))
                {
                    KeepSaleDiscountFixed(row);
                    continue;
                }

                SetDiscountBreakdown(
                    row,
                    GetCellDecimal(row, "Auto_Discount"),
                    0,
                    0);
            }

            rewardApplied = false;
            rewardDiscountPercent = 0;
            rewardPurchaseAmount = 0;
            lastRewardCheckMobile = "";
            lastRewardCheckGrandTotal = -1;
            currentMembership = "";

            RecalculateRowAmounts();
        }

        private void AskRewardRedemption(
            decimal rewardDiscount,
            decimal previousPurchase,
            decimal currentBill,
            decimal eligiblePurchase)
        {
            DialogResult dr =
                MessageBox.Show(
                $"🎉 Reward Available!\n\n" +
                $"Previous Purchase : ₹{previousPurchase:N2}\n" +
                $"Current Bill      : ₹{currentBill:N2}\n" +
                $"-----------------------------\n" +
                $"Eligible Amount   : ₹{eligiblePurchase:N2}\n\n" +
                $"Reward Discount   : {rewardDiscount}%\n\n" +
                $"Do you want to redeem this reward discount?",
                "Reward Program",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (dr != DialogResult.Yes)
            {
                rewardApplied = false;
                rewardDiscountPercent = 0;
                currentMembership = "";
                rewardPurchaseAmount = eligiblePurchase;
                return;
            }

            if (!HasRewardApplicableRows())
            {
                MessageBox.Show(
                    "Reward lagane ke liye bill mein item hona chahiye.",
                    "Reward Program",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                rewardApplied = false;
                rewardDiscountPercent = 0;
                currentMembership = "";
                return;
            }

            if (!HasNormalRewardItem())
            {
                MessageBox.Show(
                    "Is bill par sirf sale item hai.\nReward sale item par nahi lagta, isliye yeh reward agle bill ke liye bacha rahega.",
                    "Reward Program",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                rewardApplied = false;
                rewardDiscountPercent = 0;
                currentMembership = "";
                return;
            }

            rewardApplied = true;
            rewardDiscountPercent = rewardDiscount;
            lastRewardMobile = txtMobile.Text.Trim();

            ApplyRewardDiscount();
        }

        private bool HasRewardApplicableRows()
        {
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;
                if (row.Cells[0].Value == null)
                    continue;
                return true;
            }
            return false;
        }

        private bool HasNormalRewardItem()
        {
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;
                if (!IsManualDiscountRow(row))
                    return true;
            }
            return false;
        }

        private void ApplyRewardDiscount()
        {
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                if (SpecialPercentOwnsLines())
                {
                    if (IsManualDiscountRow(row))
                    {
                        KeepSaleDiscountFixed(row);
                        continue;
                    }

                    row.Cells["Reward_Discount"].Value = rewardDiscountPercent;
                    row.Cells["Manual_Discount"].Value = 0m;
                    row.Cells[1].Value = CouponShownPercent();
                    continue;
                }

                if (IsManualDiscountRow(row))
                {
                    KeepSaleDiscountFixed(row);
                    continue;
                }

                SetDiscountBreakdown(
                    row,
                    GetCellDecimal(row, "Auto_Discount"),
                    0,
                    rewardDiscountPercent);
            }

            RecalculateRowAmounts();
        }

        private void TxtMobile_Validating(object sender, CancelEventArgs e)
        {
            string mobile = txtMobile.Text.Trim();
            if (string.IsNullOrWhiteSpace(mobile))
                return; // walk-in customer allowed

            if (!IsValidMobile(mobile))
            {
                MessageBox.Show("Enter valid 10 digit mobile number.");
                e.Cancel = true;
            }
        }

        private TextBox CreateTextBox(int left, int top)
        {
            return new TextBox
            {
                Left = left,
                Top = top,
                Width = 220
            };
        }

        private void TxtBarcode_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                string barcode = txtBarcode.Text.Trim();

                if (string.IsNullOrWhiteSpace(barcode))
                {
                    MessageBox.Show("Scan barcode first.");
                    return;
                }
                if (barcode.Length > 60)
                {
                    MessageBox.Show("Barcode format invalid.");
                    AddDraftScan(barcode, "Barcode format invalid.");
                    txtBarcode.Clear();
                    return;
                }

                if (TryConsumeBarcodeAsCoupon(barcode))
                {
                    txtBarcode.Clear();
                    e.SuppressKeyPress = true;
                    return;
                }

                // 🔥 VALIDATION FIRST
                bool isValid = ValidateItemBeforeLoad(barcode, out string validationReason);

                if (!isValid)
                {
                    AddDraftScan(barcode, validationReason);
                    txtBarcode.Clear();
                    return; // ❌ STOP HERE (VERY IMPORTANT)
                }

                // ✅ ONLY IF VALID
                bool loaded = LoadItem(barcode, out string loadReason);
                if (!loaded)
                {
                    AddDraftScan(barcode, loadReason);
                }
                else
                {
                    RemoveDraftIfExists(barcode);
                }

                txtBarcode.Clear();
            }
        }

        private bool ValidateItemBeforeLoad(string barcode, out string failureReason)
        {
            failureReason = "";
            using (MySqlConnection conn = DB.GetConnection())
            {
                try
                {
                    conn.Open();
                }
                catch (Exception ex)
                {
                    failureReason = "Database connection failed.";
                    MessageBox.Show($"Database connection failed ❌\n{ex.Message}");
                    return false;
                }

                string query = @"
        SELECT s.quantity 
        FROM inv_items_master i
LEFT JOIN inv_stock s ON LOWER(TRIM(i.item_code)) = LOWER(TRIM(s.item_code))
        WHERE i.item_code = @code
        LIMIT 1";

                MySqlCommand cmd = new MySqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@code", barcode);

                MySqlDataReader reader = cmd.ExecuteReader();

                // ❌ Item not found
                if (!reader.Read())
                {
                    failureReason = "Item not found.";
                    MessageBox.Show("Item not found ❌");
                    return false;
                }

                // ❌ Stock entry missing
                if (reader["quantity"] == DBNull.Value)
                {
                    failureReason = "Item stock entry missing.";
                    MessageBox.Show("Item stock me exist nahi karta ❌");
                    return false;
                }

                if (!int.TryParse(reader["quantity"]?.ToString(), out int availableQty))
                {
                    failureReason = "Invalid stock quantity.";
                    MessageBox.Show("Invalid stock quantity found for this item ❌");
                    return false;
                }

                // ❌ Out of stock
                if (availableQty <= 0)
                {
                    failureReason = "Out of stock.";
                    MessageBox.Show("Out of stock ❌");
                    return false;
                }

                reader.Close(); // IMPORTANT

                // 🔥 EXISTING QTY IN GRID (VERY IMPORTANT)
                int existingQty = 0;

                foreach (DataGridViewRow row in dgvRight.Rows)
                {
                    if (row.IsNewRow)
                        continue;

                    if (row.Cells["Item_Code"].Value != null &&
                        row.Cells["Item_Code"].Value.ToString() == barcode)
                    {
                        int.TryParse(row.Cells[4].Value?.ToString(), out existingQty);
                        break;
                    }
                }

                // 🔥 FINAL CHECK (MAIN LOGIC)
                if (existingQty + 1 > availableQty)
                {
                    failureReason = $"Stock: {availableQty}, Already Added: {existingQty}.";
                    MessageBox.Show($"Stock: {availableQty}, Already Added: {existingQty} ❌");
                    return false;
                }

                return true;
            }
        }

        private Bitmap GenerateBarcode(string text)
        {
            var writer = new BarcodeWriter<Bitmap>
            {
                Format = BarcodeFormat.CODE_128,
                Options = new EncodingOptions
                {
                    Width = 180,
                    Height = 50,
                    Margin = 1
                },
                Renderer = new BitmapRenderer()
            };

            return writer.Write(text);
        }

        private bool LoadItem(string barcode, out string failureReason)
        {
            failureReason = "";
            using (MySqlConnection conn = DB.GetConnection())
            {
                try
                {
                    conn.Open();
                }
                catch (Exception ex)
                {
                    failureReason = "Database connection failed.";
                    MessageBox.Show($"Database connection failed ❌\n{ex.Message}");
                    return false;
                }

                DB.EnsureAgeDiscountSchema(conn);

                string query = @"
                SELECT
                    i.id,
                    i.item_code,
                    i.item_name,
                    i.size,
                    IFNULL(i.color,'') AS color,
                    IFNULL(i.main_category,'') AS main_category,
                    IFNULL(i.sub_category,'') AS sub_category,
                    IFNULL(i.gender,'') AS gender,
                    s.date_added AS stock_date_added,
                    i.selling_price,
                    i.GST
                FROM inv_items_master i
                LEFT JOIN inv_stock s ON LOWER(TRIM(i.item_code)) = LOWER(TRIM(s.item_code))
                WHERE i.item_code=@item_code
                LIMIT 1;";
                MySqlCommand cmd = new MySqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@item_code", barcode);

                MySqlDataReader reader = cmd.ExecuteReader();

                if (!reader.Read())
                {
                    failureReason = "Item not found.";
                    MessageBox.Show("Item Not Found ❌");
                    return false;
                }

                if (!int.TryParse(reader["id"]?.ToString(), out int itemId))
                {
                    failureReason = "Invalid item id.";
                    MessageBox.Show("Invalid item id found ❌");
                    return false;
                }
                string itemcode = reader["item_code"].ToString();
                string name = reader["item_name"].ToString();
                string size = reader["size"].ToString();
                string color = reader["color"].ToString();
                string mainCategory = reader["main_category"].ToString();
                string subCategory = reader["sub_category"].ToString();
                string gender = reader["gender"].ToString();
                DateTime stockAddedOn = DateTime.Now;
                DateTime.TryParse(reader["stock_date_added"]?.ToString(), out stockAddedOn);
                if (!decimal.TryParse(reader["selling_price"]?.ToString(), out decimal finalPrice))
                {
                    failureReason = "Invalid selling price.";
                    MessageBox.Show("Invalid selling price found ❌");
                    return false;
                }
                if (!decimal.TryParse(reader["GST"]?.ToString(), out decimal gstPercent))
                {
                    failureReason = "Invalid GST value.";
                    MessageBox.Show("Invalid GST value found ❌");
                    return false;
                }

                reader.Close();

                // Prefer inv_stock.date_added (stock-in date) for age-based discount.
                // Do this AFTER closing reader to avoid "open DataReader" issues.
                try
                {
                    using var stockDateCmd = new MySqlCommand(
                        "SELECT date_added FROM inv_stock WHERE LOWER(TRIM(item_code))=LOWER(TRIM(@code)) LIMIT 1",
                        conn
                    );
                    stockDateCmd.Parameters.AddWithValue("@code", itemcode);
                    object sd = stockDateCmd.ExecuteScalar();
                    if (sd != null && DateTime.TryParse(sd.ToString(), out DateTime parsed))
                        stockAddedOn = parsed;
                }
                catch { }

                decimal defaultDiscount = GetAutoDiscountPercent(conn, itemcode ?? "", currentCustomerIsStaff);
                decimal currentRewardDiscount = rewardApplied ? rewardDiscountPercent : 0;
                decimal effectiveDiscount = ClampDiscount(defaultDiscount + currentRewardDiscount);
                decimal shownDiscount = SpecialPercentOwnsLines()
                    ? CouponShownPercent()
                    : effectiveDiscount;
                //DebugDiscountDecision(itemcode ?? "", mainCategory ?? "", stockAddedOn, defaultDiscount);
                int qty = 1;

                CalculateLineAmounts(
                    finalPrice,
                    gstPercent,
                    shownDiscount,
                    qty,
                    out decimal subtotal,
                    out decimal gstAmount,
                    out decimal total
                );

                //decimal gross = finalPrice * qty;

                // 🔥 STOCK CHECK
                string stockQuery = "SELECT quantity FROM inv_stock WHERE item_code=@code LIMIT 1";
                MySqlCommand stockCmd = new MySqlCommand(stockQuery, conn);
                stockCmd.Parameters.AddWithValue("@code", itemcode);

                object stockResult = stockCmd.ExecuteScalar();

                if (stockResult == null)
                {
                    failureReason = "Item stock entry missing.";
                    MessageBox.Show("Item stock me exist nahi karta ❌");
                    return false;
                }

                if (!int.TryParse(stockResult?.ToString(), out int availableQty))
                {
                    failureReason = "Invalid stock quantity.";
                    MessageBox.Show("Invalid stock quantity found ❌");
                    return false;
                }

                if (availableQty <= 0)
                {
                    failureReason = "Out of stock.";
                    MessageBox.Show("Out of stock ❌");
                    return false;
                }

                // 🔥 CHECK EXISTING QTY IN GRID
                int existingQty = 0;
                DataGridViewRow existingRow = null;

                foreach (DataGridViewRow row in dgvRight.Rows)
                {
                    if (row.IsNewRow)
                        continue;

                    if (row.Cells["Item_Code"].Value != null &&
                        row.Cells["Item_Code"].Value.ToString() == itemcode)
                    {
                        int.TryParse(row.Cells[4].Value?.ToString(), out existingQty);
                        existingRow = row;
                        break;
                    }
                }

                // 🔥 FINAL CHECK (MAIN LOGIC)
                if (existingQty + 1 > availableQty)
                {
                    failureReason = $"Stock: {availableQty}, Already Added: {existingQty}.";
                    MessageBox.Show($"Stock: {availableQty}, Already Added: {existingQty} ❌");
                    return false;
                }

                // 🔥 IF ITEM ALREADY IN GRID → INCREMENT
                if (existingRow != null)
                {
                    qty = existingQty + 1;

                    bool isManual = IsManualDiscountRow(existingRow);

                    decimal discount;

                    decimal currentDiscount = GetCellDecimal(existingRow, 1);
                    decimal autoDiscount = defaultDiscount;
                    decimal manualDiscount = GetCellDecimal(existingRow, "Manual_Discount");
                    decimal rowRewardDiscount = rewardApplied ? rewardDiscountPercent : 0m;

                    if (!isManual)
                    {
                        discount = ClampDiscount(autoDiscount + rowRewardDiscount);
                        SetDiscountBreakdown(existingRow, autoDiscount, 0, rowRewardDiscount);
                    }
                    else
                    {
                        if (manualDiscount <= 0)
                            manualDiscount = currentDiscount;

                        existingRow.Cells["Manual_Discount"].Value = ClampDiscount(manualDiscount);
                        KeepSaleDiscountFixed(existingRow);
                        discount = GetCellDecimal(existingRow, 1);
                    }

                    if (SpecialPercentOwnsLines() && !isManual)
                    {
                        discount = CouponShownPercent();
                        existingRow.Cells[1].Value = discount;
                    }

                    CalculateLineAmounts(
                        finalPrice,
                        gstPercent,
                        discount,
                        qty,
                        out subtotal,
                        out gstAmount,
                        out total);

                    decimal gross = Round2(finalPrice * qty);

                    existingRow.Cells[4].Value = qty;
                    existingRow.Cells[5].Value = gross;      // Gross
                    existingRow.Cells[6].Value = subtotal;   // Taxable
                    existingRow.Cells[7].Value = gstAmount;  // GST
                    existingRow.Cells[8].Value = total;      // Net

                    existingRow.Cells["Item_Id"].Value = itemId;
                    existingRow.Cells["Color"].Value = color;
                    HighlightLastScan(existingRow, qtyOnly: true);
                }
                else
                {
                    CalculateLineAmounts(
                        finalPrice,
                        gstPercent,
                        shownDiscount,
                        qty,
                        out subtotal,
                        out gstAmount,
                        out total);

                    decimal gross = Round2(finalPrice * qty);

                    dgvRight.Rows.Add(
                        name,               // 0 Item
                        shownDiscount, // 1 Discount %
                        size,               // 2 Size
                        finalPrice,         // 3 Price
                        qty,                // 4 Qty
                        gross,              // 5 Gross
                        subtotal,           // 6 Taxable
                        gstAmount,          // 7 GST
                        total,              // 8 Net
                        gstPercent,
                        itemcode,
                        itemId,
                        color,
                        0, // Discount_Manual
                        defaultDiscount,
                        0,
                        currentRewardDiscount
                    );
                    HighlightLastScan(dgvRight.Rows[dgvRight.Rows.Count - 1], qtyOnly: false);
                }

                RecalculateTotals();
                MaybeCheckRewardDiscount();
            }

            return true;
        }

        private void HighlightLastScan(DataGridViewRow row, bool qtyOnly)
        {
            if (row == null || row.Index < 0)
                return;

            int previous = lastScanRowIndex;
            lastScanRowIndex = row.Index;
            lastScanQtyOnly = qtyOnly;

            if (previous >= 0 && previous < dgvRight.Rows.Count)
                dgvRight.InvalidateRow(previous);
            dgvRight.InvalidateRow(row.Index);
        }

        private void DgvRight_LastScanCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex != lastScanRowIndex)
                return;

            Color fill = lastScanQtyOnly && e.ColumnIndex == 4
                ? ScanQtyCellColor
                : lastScanQtyOnly
                    ? ScanQtyRowTint
                    : ScanNewRowColor;

            e.CellStyle.BackColor = fill;
            e.CellStyle.SelectionBackColor = fill;
        }

        private int GetAgeMonths(DateTime addedOn, DateTime now)
        {
            DateTime a = addedOn.Date;
            DateTime n = now.Date;

            if (n < a)
                return 0;

            int months = (n.Year - a.Year) * 12 + (n.Month - a.Month);
            if (n.Day < a.Day)
                months -= 1;

            return Math.Max(0, months);
        }

        private decimal GetAutoDiscountPercent(MySqlConnection conn, string itemCode, string mainCategory, string subCategory, string gender, DateTime addedOn)
        {
            try
            {
                int ageMonths = GetAgeMonths(addedOn, DateTime.Now);

                // Rule precedence:
                // 1) More specific rule wins (item_code > category > sub_category > gender)
                // 2) If tie, higher min_age_months wins (closest threshold)
                // 3) If tie, higher discount_percent wins
                using var cmd = new MySqlCommand(@"
                    SELECT IFNULL(discount_percent,0)
                    FROM inv_age_discount_rules
                    WHERE is_active = 1
                      AND min_age_months <= @age
                      AND (item_code IS NULL OR TRIM(item_code) = '' OR LOWER(TRIM(item_code)) = LOWER(TRIM(@code)))
                      AND (main_category IS NULL OR TRIM(main_category) = '' OR LOWER(TRIM(main_category)) = LOWER(TRIM(@cat)))
                      AND (sub_category IS NULL OR TRIM(sub_category) = '' OR LOWER(TRIM(sub_category)) = LOWER(TRIM(@sub)))
                      AND (gender IS NULL OR TRIM(gender) = '' OR LOWER(TRIM(gender)) = LOWER(TRIM(@gender)))
                    ORDER BY
                      (
                        CASE WHEN item_code IS NOT NULL AND TRIM(item_code) <> '' THEN 8 ELSE 0 END +
                        CASE WHEN main_category IS NOT NULL AND TRIM(main_category) <> '' THEN 4 ELSE 0 END +
                        CASE WHEN sub_category IS NOT NULL AND TRIM(sub_category) <> '' THEN 2 ELSE 0 END +
                        CASE WHEN gender IS NOT NULL AND TRIM(gender) <> '' THEN 1 ELSE 0 END
                      ) DESC,
                      min_age_months DESC,
                      discount_percent DESC
                    LIMIT 1;", conn);

                cmd.Parameters.AddWithValue("@age", ageMonths);
                cmd.Parameters.AddWithValue("@code", (itemCode ?? "").Trim());
                cmd.Parameters.AddWithValue("@cat", (mainCategory ?? "").Trim());
                cmd.Parameters.AddWithValue("@sub", (subCategory ?? "").Trim());
                cmd.Parameters.AddWithValue("@gender", (gender ?? "").Trim());

                object val = cmd.ExecuteScalar();
                if (val == null)
                    return 0;

                if (!decimal.TryParse(val.ToString(), out decimal d))
                    return 0;

                if (d < 0) d = 0;
                if (d > 100) d = 100;
                return d;
            }
            catch
            {
                return 0;
            }
        }

        private decimal GetAutoDiscountPercent(MySqlConnection conn, string itemCode, bool isStaffCustomer)
            => AutoDiscountHelper.GetAutoDiscountPercent(conn, itemCode, isStaffCustomer);

        private void DebugDiscountDecision(string itemCode, string mainCategory, DateTime stockAddedOn, decimal discountPercent)
        {
            if (!DiscountDebugEnabled)
                return;

            int ageMonths = GetAgeMonths(stockAddedOn, DateTime.Now);
            MessageBox.Show($"DiscDebug\nCode: {itemCode}\nCat: {mainCategory}\nStockAdded: {stockAddedOn:yyyy-MM-dd}\nAgeMonths: {ageMonths}\nApplied%: {discountPercent:0.##}");
        }

        private void RecalculateTotals()
        {
            SumItemTotalsFromGrid();
            EnsureAppliedRewardStillEligible();
            if (!couponApplyBusy)
                ApplyValidatedCouponToTotals(showMessage: false);
        }

        private void SumItemTotalsFromGrid()
        {
            grandTotal = 0;
            totaltaxableamount = 0;
            totalgst = 0;
            hasShownRecalcDataError = false;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                // Taxable = Cell[6]
                // GST     = Cell[7]
                // Net     = Cell[8]

                if (row.Cells[6].Value != null)
                {
                    if (!decimal.TryParse(row.Cells[6].Value?.ToString(), out decimal taxable) ||
                        !decimal.TryParse(row.Cells[7].Value?.ToString(), out decimal gst) ||
                        !decimal.TryParse(row.Cells[8].Value?.ToString(), out decimal total))
                    {
                        if (!hasShownRecalcDataError)
                        {
                            MessageBox.Show(
                                "Some row amount values are invalid. Please check Qty or rescan item.");

                            hasShownRecalcDataError = true;
                        }

                        continue;
                    }

                    totaltaxableamount += taxable;
                    totalgst += gst;
                    grandTotal += total;
                }
            }

            totaltaxableamount = Round2(totaltaxableamount);
            totalgst = Round2(totalgst);
            itemsGrandTotal = Round2(grandTotal);
        }



        private void TxtMobileSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                TriggerCustomerCheck();
            }
        }

        private void AddDraftScan(string barcode, string reason)
        {
            string trimmed = barcode?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(trimmed))
                return;

            draftScans.Insert(0, new DraftScan
            {
                Time = DateTime.Now,
                Barcode = trimmed,
                Reason = string.IsNullOrWhiteSpace(reason) ? "Not added." : reason.Trim()
            });

            UpdateDraftVisibility();
        }

        private void RemoveDraftIfExists(string barcode)
        {
            string trimmed = barcode?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(trimmed))
                return;

            for (int i = draftScans.Count - 1; i >= 0; i--)
            {
                if (string.Equals(draftScans[i].Barcode, trimmed, StringComparison.OrdinalIgnoreCase))
                    draftScans.RemoveAt(i);
            }

            UpdateDraftVisibility();
        }

        private void UpdateDraftVisibility()
        {
            if (draftPanel == null)
                return;

            bool hasDraft = draftScans.Count > 0;
            draftPanel.Visible = hasDraft;
            UpdateActionButtonsState();
        }

        private bool DraftBlocksBill(bool showMessage)
        {
            if (draftScans.Count == 0)
                return false;

            if (showMessage)
            {
                string reason = draftScans[0].Reason ?? "";
                string countText = draftScans.Count == 1
                    ? "1 item is still in Draft (Not Added Items)."
                    : draftScans.Count + " items are still in Draft (Not Added Items).";
                MessageBox.Show(
                    "Bill cannot continue. " + countText +
                    (reason.Length == 0 ? "" : "\n" + reason) +
                    "\nRetry that item or clear the draft first.");
            }

            return true;
        }

        private void RetrySelectedDraft()
        {
            if (dgvDraft == null || dgvDraft.CurrentRow == null)
                return;

            if (dgvDraft.CurrentRow.DataBoundItem is not DraftScan selected)
                return;

            txtBarcode.Text = selected.Barcode;
            txtBarcode.Focus();

            bool isValid = ValidateItemBeforeLoad(selected.Barcode, out string validationReason);
            if (!isValid)
            {
                selected.Time = DateTime.Now;
                selected.Reason = validationReason;
                dgvDraft.Refresh();
                return;
            }

            bool loaded = LoadItem(selected.Barcode, out string loadReason);
            if (!loaded)
            {
                selected.Time = DateTime.Now;
                selected.Reason = loadReason;
                dgvDraft.Refresh();
                return;
            }

            RemoveDraftIfExists(selected.Barcode);
        }

        private void BtnCheckMobile_Click(object sender, EventArgs e)
        {
            TriggerCustomerCheck();
        }

        private void TriggerCustomerCheck()
        {
            string mobile = txtMobile.Text.Trim();
            if (!IsValidMobile(mobile))
            {
                MessageBox.Show("Enter valid 10 digit mobile number");
                txtMobile.Focus();
                return;
            }

            LoadCustomerByMobile(mobile);
            RefreshAutoDiscountsForCurrentCustomer();
        }



        private void LoadCustomerByMobile(string mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile))
                return;

            using (MySqlConnection conn = DB.GetConnection())
            {
                conn.Open();
                DB.EnsureAgeDiscountSchema(conn);
                currentCustomerIsStaff = IsStaffMobile(conn, mobile);

                string query = "SELECT * FROM inv_customers WHERE phone=@phone";
                MySqlCommand cmd = new MySqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@phone", mobile);

                MySqlDataReader reader = cmd.ExecuteReader();

                if (reader.Read())
                {
                    if (!int.TryParse(reader["id"]?.ToString(), out currentCustomerId))
                    {
                        MessageBox.Show("Invalid customer id found.");
                        currentCustomerId = 0;
                        return;
                    }
                    txtName.Text = reader["first_name"].ToString();
                    txtSurname.Text = reader["sur_name"].ToString();

                    lblCustomerStatus.Text = currentCustomerIsStaff ? "Existing Customer (Staff)" : "✓ Existing Customer";
                    lblCustomerStatus.ForeColor = Color.Green;
                }
                else
                {
                    currentCustomerId = 0;
                    txtName.Clear();
                    txtSurname.Clear();

                    lblCustomerStatus.Text = currentCustomerIsStaff ? "Staff" : "New Customer";
                    lblCustomerStatus.ForeColor = currentCustomerIsStaff ? Color.Green : Color.DarkOrange;
                }
            }
        }

        private bool IsStaffMobile(MySqlConnection conn, string mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile))
                return false;

            try
            {
                using var cmd = new MySqlCommand(
                    "SELECT COUNT(*) FROM inv_users WHERE status=1 AND role='Staff' AND phone=@phone",
                    conn);
                cmd.Parameters.AddWithValue("@phone", mobile.Trim());
                object result = cmd.ExecuteScalar();
                return result != null && Convert.ToInt32(result) > 0;
            }
            catch
            {
                return false;
            }
        }

        private void RefreshAutoDiscountsForCurrentCustomer()
        {
            if (dgvRight.Rows.Count == 0)
                return;

            try
            {
                using MySqlConnection conn = DB.GetConnection();
                conn.Open();
                DB.EnsureAgeDiscountSchema(conn);

                foreach (DataGridViewRow row in dgvRight.Rows)
                {
                    if (row.IsNewRow)
                        continue;

                    string itemCode = row.Cells["Item_Code"].Value?.ToString() ?? "";
                    if (string.IsNullOrWhiteSpace(itemCode))
                        continue;

                    bool isManual = IsManualDiscountRow(row);

                    decimal autoDiscount = GetAutoDiscountPercent(conn, itemCode, currentCustomerIsStaff);
                    decimal rowRewardDiscount = rewardApplied ? rewardDiscountPercent : GetCellDecimal(row, "Reward_Discount");

                    if (isManual)
                        KeepSaleDiscountFixed(row);
                    else
                        SetDiscountBreakdown(row, autoDiscount, 0, rowRewardDiscount);
                }

                RecalculateRowAmounts();
            }
            catch
            {
            }
        }

        private void BtnUpdateCustomer_Click(object sender, EventArgs e)
        {
            string mobile = txtMobile.Text.Trim();
            if (!IsValidMobile(mobile))
            {
                MessageBox.Show("Enter valid 10 digit mobile number");
                return;
            }

            using (MySqlConnection conn = DB.GetConnection())
            {
                conn.Open();

                if (currentCustomerId == 0)
                {
                    // Insert new customer
                    string insertQuery = @"INSERT INTO inv_customers 
                (first_name, sur_name, phone, status, date_added)
                VALUES (@fname, @sname, @phone, 1, NOW())";

                    MySqlCommand cmd = new MySqlCommand(insertQuery, conn);
                    cmd.Parameters.AddWithValue("@fname", txtName.Text.Trim());
                    cmd.Parameters.AddWithValue("@sname", txtSurname.Text.Trim());
                    cmd.Parameters.AddWithValue("@phone", mobile);

                    cmd.ExecuteNonQuery();

                    MessageBox.Show("Customer Added Successfully ✅");
                }
                else
                {
                    // Update existing customer
                    string updateQuery = @"UPDATE inv_customers 
                SET first_name=@fname,
                    sur_name=@sname,
                    phone=@phone,
                    date_updated=NOW()
                WHERE id=@id";

                    MySqlCommand cmd = new MySqlCommand(updateQuery, conn);
                    cmd.Parameters.AddWithValue("@fname", txtName.Text.Trim());
                    cmd.Parameters.AddWithValue("@sname", txtSurname.Text.Trim());
                    cmd.Parameters.AddWithValue("@phone", mobile);
                    cmd.Parameters.AddWithValue("@id", currentCustomerId);

                    cmd.ExecuteNonQuery();

                    MessageBox.Show("Customer Updated Successfully ✅");
                }
            }
        }

        private void BtnPrint_Click(object sender, EventArgs e)
        {
            if (!ValidateBill())
                return;

            // Resume policy: ONLY after Print is clicked.
            // Scanning / hold / typing before this — no checkpoint; crash = re-enter bill.
            try
            {
                PendingSaleStore.Save(BuildPendingCheckpoint(PendingSaleStage.PrintClicked, 0));
            }
            catch
            {
            }

            btnPrint.Enabled = false;
            try
            {
                bool savedAndPrinted = SaveSaleAndPrint();
                if (!savedAndPrinted)
                    return;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Print failed: " + ex.Message);
            }
            finally
            {
                UpdateActionButtonsState();
            }
        }

        private bool HasAtLeastOneItem()
        {
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (!row.IsNewRow && row.Cells.Count > 0 && row.Cells[0].Value != null &&
                    !string.IsNullOrWhiteSpace(row.Cells[0].Value.ToString()))
                {
                    return true;
                }
            }
            return false;
        }

        private void UpdateActionButtonsState()
        {
            if (dgvRight == null)
                return;

            bool hasItem = HasAtLeastOneItem();
            bool canPrint = hasItem && draftScans.Count == 0;
            if (btnPrint != null)
            {
                btnPrint.Enabled = canPrint;
                btnPrint.BackColor = canPrint ? PrintEnabledColor : DisabledButtonColor;
            }
            if (btnReset != null)
            {
                btnReset.Enabled = hasItem;
                btnReset.BackColor = hasItem ? ResetEnabledColor : DisabledButtonColor;
            }
        }

        private int GetPrintableItemCount()
        {
            int itemCount = 0;
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (!row.IsNewRow && row.Cells[0].Value != null)
                    itemCount++;
            }
            return itemCount;
        }

        private void ConfigureReceiptPaperSize()
        {
            int itemCount = GetPrintableItemCount();
            // Base includes header/footer + return policy block.
            // Keep some extra room for customer details + discount breakdown per item.
            int baseHeight = 650 + ReceiptCalculations.InstagramFooterHeight;
            int summaryLines = ReceiptCalculations.SaleBillLines(ReadSaleCuts()).Length;
            int perItemHeight = summaryLines > 3 ? 120 : 100;
            int extraCouponLines = summaryLines * 16;
            int dynamicHeight = baseHeight + extraCouponLines + (itemCount * perItemHeight);

            PaperSize customSize = new PaperSize("Custom", 300, dynamicHeight);
            printDocument.DefaultPageSettings.PaperSize = customSize;
        }

        private void PrintDocument_PrintPage(object sender, PrintPageEventArgs e)
        {
            Graphics g = e.Graphics;
            int gatewayQuantity = 0;

            // ✅ Fix printer margin issue
            g.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);

            int pageWidth = e.PageSettings.PaperSize.Width;

            Font headerFont = new Font("Segoe UI", 12, FontStyle.Bold);
            Font normalFont = new Font("Segoe UI", 8);
            Font boldFont = new Font("Segoe UI", 8, FontStyle.Bold);
            Font totalFont = new Font("Segoe UI", 10, FontStyle.Bold);
            Font policyFont = new Font("Segoe UI", 7);
            Font policyHeaderFont = new Font("Segoe UI", 8, FontStyle.Bold);

            float y = 5;
            int itemNumber = 1;

            // ===== Header (CENTERED) =====
            string title = StoreName;
            SizeF titleSize = g.MeasureString(title, headerFont);
            g.DrawString(title, headerFont, Brushes.Black, (pageWidth - titleSize.Width) / 2, y);
            y += 20;
            string address1 = StoreAddressLine1;
            SizeF add1Size = g.MeasureString(address1, normalFont);
            g.DrawString(address1, normalFont, Brushes.Black, (pageWidth - add1Size.Width) / 2, y);
            y += 13;
            string address2 = StoreAddressLine2;
            SizeF add2Size = g.MeasureString(address2, normalFont);
            g.DrawString(address2, normalFont, Brushes.Black, (pageWidth - add2Size.Width) / 2, y);
            y += 15;

            g.DrawString($"Invoice: {lastOrderId}", normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString("Date: " + DateTime.Now.ToString("dd-MM-yyyy HH:mm"), normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString("Payment: " + (cmbPaymentMethod?.Text ?? "Cash"), normalFont, Brushes.Black, 5, y);
            y += 15;

            // ===== Customer Details =====
            string customerName = $"{(txtName?.Text ?? "").Trim()} {(txtSurname?.Text ?? "").Trim()}".Trim();
            string customerMobile = (txtMobile?.Text ?? "").Trim();

            if (string.IsNullOrWhiteSpace(customerName))
                customerName = "Walk-in";

            if (string.IsNullOrWhiteSpace(customerMobile))
                customerMobile = "-";

            g.DrawString($"Customer: {customerName}", normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString($"Mobile: {customerMobile}", normalFont, Brushes.Black, 5, y);
            y += 15;

            if (!string.IsNullOrWhiteSpace(currentMembership))
            {
                g.DrawString($"Membership: {currentMembership}",normalFont,Brushes.Black,5,y);
                y += 15;
            }

            g.DrawString(new string('-', 48), normalFont, Brushes.Black, 5, y);
            y += 15;

            // ===== Items =====
            for (int i = 0; i < dgvRight.Rows.Count; i++)
            {
                if (dgvRight.Rows[i].IsNewRow)
                    continue;

                if (dgvRight.Rows[i].Cells[0].Value != null)
                {
                    string name = dgvRight.Rows[i].Cells[0].Value.ToString();
                    string discountText = dgvRight.Rows[i].Cells[1].Value?.ToString() ?? "0";
                    string size = dgvRight.Rows[i].Cells[2].Value.ToString();
                    string itemCode = dgvRight.Rows[i].Cells["Item_Code"].Value?.ToString() ?? "";

                    if (!decimal.TryParse(dgvRight.Rows[i].Cells[3].Value?.ToString(), out decimal priceVal) ||
                     !int.TryParse(dgvRight.Rows[i].Cells[4].Value?.ToString(), out int qtyVal) ||
                     !decimal.TryParse(dgvRight.Rows[i].Cells[5].Value?.ToString(), out decimal grossVal) ||
                     !decimal.TryParse(dgvRight.Rows[i].Cells[6].Value?.ToString(), out decimal subtotalVal) ||
                     !decimal.TryParse(dgvRight.Rows[i].Cells[7].Value?.ToString(), out decimal gstVal) ||
                     !decimal.TryParse(dgvRight.Rows[i].Cells[8].Value?.ToString(), out decimal totalVal) ||
                     !decimal.TryParse(dgvRight.Rows[i].Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                    {
                        MessageBox.Show($"Invalid amount data in row {i + 1}. Please check bill before printing.");
                        e.HasMorePages = false;
                        return;
                    }

                    if (!decimal.TryParse(discountText, out decimal discountPercentVal))
                        discountPercentVal = 0;
                    if (discountPercentVal < 0)
                        discountPercentVal = 0;

                    decimal originalTotalInclTax = Round2(priceVal * qtyVal);
                    decimal discountAmountInclTax = Round2(originalTotalInclTax - totalVal);
                    if (discountAmountInclTax < 0)
                        discountAmountInclTax = 0;

                    gatewayQuantity = gatewayQuantity + qtyVal;

                    g.DrawString($"Item {itemNumber}: {name}", boldFont, Brushes.Black, 5, y);
                    y += 13;

                    g.DrawString($"Code: {itemCode}  Size : {size}", normalFont, Brushes.Black, 4, y);
                    y += 13;

                    //if (!string.IsNullOrWhiteSpace(size))
                    //{
                    //    g.DrawString($"Size : {size}", normalFont, Brushes.Black, 5, y);
                    //    y += 13;
                    //}

                    g.DrawString($"Price: {priceVal:0.00}  Qty: {qtyVal}  Gross: {grossVal:0.00}",normalFont,Brushes.Black,4,y);
                    y += 13;

                    //g.DrawString($"Gross : {grossVal:0.00}",normalFont,Brushes.Black,5,y);
                    //y += 13;

                    g.DrawString($"Discount : {discountPercentVal:0.##}% (-{discountAmountInclTax:0.00})",normalFont,Brushes.Black,4,y);
                    y += 13;

                    bool manualRow = IsManualDiscountRow(dgvRight.Rows[i]);
                    bool percentCoupon = SpecialPercentOwnsLines();
                    ReceiptCalculations.SplitLineCuts(
                        priceVal,
                        qtyVal,
                        manualRow || percentCoupon ? 0m : GetCellDecimal(dgvRight.Rows[i], "Auto_Discount"),
                        manualRow ? GetCellDecimal(dgvRight.Rows[i], "Manual_Discount") : 0m,
                        manualRow ? 0m : RowRewardPercent(dgvRight.Rows[i]),
                        percentCoupon && !manualRow ? specialCouponPercent : 0m,
                        out _,
                        out _,
                        out decimal rowMall,
                        out decimal rowManual,
                        out decimal rowReward,
                        out decimal rowCoupon);
                    if (rowMall > 0m)
                    {
                        g.DrawString($"Mall discount: -{rowMall:0.00}", normalFont, Brushes.Black, 6, y);
                        y += 13;
                    }
                    if (rowManual > 0m)
                    {
                        g.DrawString($"Manual discount: -{rowManual:0.00}", normalFont, Brushes.Black, 6, y);
                        y += 13;
                    }
                    if (SpecialPercentOwnsLines() && rowCoupon > 0m)
                    {
                        g.DrawString(
                            $"Coupon {appliedCouponCode} ({specialCouponPercent:0.##}%): -{rowCoupon:0.00}",
                            boldFont,
                            Brushes.Black,
                            6,
                            y);
                        y += 13;
                    }
                    if (rowReward > 0m)
                    {
                        decimal rewardPercent = RowRewardPercent(dgvRight.Rows[i]);
                        g.DrawString($"Reward ({rewardPercent:0.##}%): -{rowReward:0.00}", boldFont, Brushes.Black, 6, y);
                        y += 13;
                    }

                    g.DrawString($"Taxable: {subtotalVal:0.00}  GST: {gstVal:0.00}",normalFont,Brushes.Black,4,y);
                    y += 13;

                    //g.DrawString($"GST     : {gstVal:0.00}",normalFont,Brushes.Black,5,y);
                    //y += 13;

                    g.DrawString($"Net: {totalVal:0.00}",boldFont,Brushes.Black,6,y);
                    y += 15;

                    g.DrawString("--------------------------------",normalFont,Brushes.Black,5,y);
                    y += 15;

                    itemNumber++;
                }
            }

            g.DrawString("Gate check quantity: " + gatewayQuantity.ToString(""), totalFont, Brushes.Black, 5, y);
            y += 15;

            // ===== Footer =====
            g.DrawString(new string('-', 48), normalFont, Brushes.Black, 5, y);
            y += 15;

            string[] saleLines = ReceiptCalculations.SaleBillLines(ReadSaleCuts());
            for (int lineIndex = 0; lineIndex < saleLines.Length; lineIndex++)
            {
                bool payableLine = lineIndex == saleLines.Length - 1;
                g.DrawString(saleLines[lineIndex], payableLine ? totalFont : boldFont, Brushes.Black, 5, y);
                y += payableLine ? 22 : 15;
            }

            SumCouponAdjustedTotals(out decimal printTaxable, out decimal printGst, out _);
            g.DrawString("Taxable: " + printTaxable.ToString("0.00"), normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString("GST: " + printGst.ToString("0.00"), normalFont, Brushes.Black, 5, y);
            y += 15;
            decimal cgstTotal = Round2(printGst / 2m);
            decimal sgstTotal = Round2(printGst - cgstTotal);
            g.DrawString("CGST: " + cgstTotal.ToString("0.00") + "  SGST: " + sgstTotal.ToString("0.00"), normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString("Total: " + grandTotal.ToString("0.00"), normalFont, Brushes.Black, 5, y);
            y += 18;

            g.DrawString("Phone: " + StorePhone, normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString("Email: " + StoreEmail, normalFont, Brushes.Black, 5, y);
            y += 15;
            g.DrawString("Website: " + StoreWebsite, normalFont, Brushes.Black, 5, y);
            y += 22;

            // ===== Return Policy =====
            g.DrawString(new string('-', 48), normalFont, Brushes.Black, 5, y);
            y += 14;
            g.DrawString("Return Policy", policyHeaderFont, Brushes.Black, 5, y);
            y += 13;
            g.DrawString("1. Return window: within 7 days from bill date.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("2. Original bill/invoice required.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("3. Item must be unused, unwashed, tags and box intact.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("4. Garments (altered/stitched) are non-returnable.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("5. Footwear with used/dirty sole non-returnable; box required.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("6. Toys opened/damaged seal/battery-used usually non-returnable,", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("   unless manufacturing defect.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("7. Socks/innerwear/accessories mostly non-returnable.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("8. No cash refund. Exchange only for same or higher value item.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("9. Counter checks: barcode match, tag match, invoice match.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("10. A sale item can be returned only against", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    items from that same sale.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("11. If a sale item is returned, you can buy", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    only a sale item.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("12. Reward applies only with a 10-digit mobile.", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    It uses purchases after the last reward plus this bill.", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    A return is subtracted from that total.", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    Reward is not applied on a sale item.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("13. A coupon is not applied on a sale item.", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    On other items, a percent coupon replaces mall discount", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    and reward is added with it.", policyFont, Brushes.Black, 5, y);
            y += 11;
            g.DrawString("14. Reward or coupon discount is not applied", policyFont, Brushes.Black, 5, y);
            y += 10;
            g.DrawString("    on a sale item.", policyFont, Brushes.Black, 5, y);
            y += 16;

            // ===== BARCODE =====
            // ===== BARCODE (ORDER ID) =====
            string barcodeText = lastOrderId.ToString();
            Bitmap barcodeImage = GenerateBarcode(barcodeText);

            if (barcodeImage != null)
            {
                //int barcodeWidth = 180;
                //int barcodeHeight = 50;

                //float barcodeX = (pageWidth - barcodeWidth) / 2;

                //// 🔥 Barcode print
                //g.DrawImage(barcodeImage, barcodeX, y, barcodeWidth, barcodeHeight);
                //y += barcodeHeight + 5;

                int barcodeWidth = 180;
                int barcodeHeight = 50;

                float barcodeX = (pageWidth - barcodeWidth) / 2;

                // Barcode Print
                g.DrawImage(barcodeImage, barcodeX, y, barcodeWidth, barcodeHeight);
                y += barcodeHeight + 5;

                // Invoice Number
                string orderText = "" + lastOrderId;

                Font textFont = new Font("Segoe UI", 9, FontStyle.Bold);

                SizeF textSize = g.MeasureString(orderText, textFont);

                float textX = (pageWidth - textSize.Width) / 2;

                g.DrawString(orderText, textFont, Brushes.Black, textX, y);

                y += textSize.Height + 5;
            }

            // ===== Thank You =====
            string thankYou = "Thank you for shopping with us";
            SizeF thankSize = g.MeasureString(thankYou, normalFont);
            g.DrawString(thankYou, normalFont, Brushes.Black, (pageWidth - thankSize.Width) / 2, y);
            y += thankSize.Height + 4;
            ReceiptCalculations.DrawInstagramFollow(g, pageWidth, y, normalFont);

            e.HasMorePages = false;
        }

        private bool SaveSaleAndPrint()
        {
            if (DraftBlocksBill(showMessage: true))
                return false;

            if (dgvRight.Rows.Count == 0)
            {
                MessageBox.Show("No items to save.");
                return false;
            }

            string couponCode = CouponCalculations.NormalizeCode(txtCouponCode?.Text);
            if (!string.IsNullOrWhiteSpace(couponCode) && !ApplyValidatedCouponToTotals(showMessage: true))
                return false;

            ConfigureReceiptPaperSize();
            PrinterRouting.ApplyReceiptReturnPrinter(printDocument);
            if (!printDocument.PrinterSettings.IsValid)
            {
                MessageBox.Show("No valid receipt printer found. Please install/select printer.");
                return false;
            }

            // If previous run already committed this bill, only reprint (avoid duplicate order).
            PendingSaleCheckpoint? existingPending = PendingSaleStore.Load();
            if (existingPending != null &&
                existingPending.OrderId > 0 &&
                (existingPending.Stage == PendingSaleStage.DbCommitted ||
                 existingPending.Stage == PendingSaleStage.PrintStarted) &&
                OrderExistsInDb(existingPending.OrderId))
            {
                lastOrderId = existingPending.OrderId;
                try
                {
                    existingPending.Stage = PendingSaleStage.PrintStarted;
                    PendingSaleStore.Save(existingPending);
                    PrinterRouting.PrintReceiptOrReturn(printDocument);
                    PendingSaleStore.Clear();
                    MessageBox.Show("Order already saved. Reprint done ✅\nOrder ID: " + existingPending.OrderId);
                    ResetBill();
                    return true;
                }
                catch (Exception printEx)
                {
                    MessageBox.Show(
                        "Order already in DB (ID: " + existingPending.OrderId +
                        "), reprint failed:\n" + printEx.Message);
                    return true;
                }
            }

            // Durable checkpoint — Print already clicked (may refresh snapshot / stage).
            PendingSaleCheckpoint pending = BuildPendingCheckpoint(PendingSaleStage.PrintClicked, 0);
            PendingSaleStore.Save(pending);

            using (MySqlConnection conn = DB.GetConnection())
            {
                conn.Open();
                EnsureOrderPaymentColumns(conn);
                if (rewardApplied && HasNormalRewardItem())
                    DB.EnsureSpecialCustomerSchema(conn);

                if (!RevalidateStockBeforeSave(conn, out string stockError))
                {
                    MessageBox.Show(stockError);
                    // Keep pending file so next start can retry the same bill.
                    return false;
                }

                MySqlTransaction transaction = conn.BeginTransaction();

                try
                {
                    int customerId = GetOrCreateCustomer(conn, transaction);
                    int orderId = InsertOrder(conn, transaction, customerId);
                    lastOrderId = orderId;
                    InsertOrderDetails(conn, transaction, orderId);
                    if (rewardApplied && HasNormalRewardItem())
                    {
                        MySqlCommand rewardCmd =
                            new MySqlCommand(@"
                            UPDATE inv_customers
                            SET reward_last_order_id=@orderId,
                                reward_return_adjust=0
                            WHERE id=@customerId",
                            conn,
                            transaction);

                        rewardCmd.Parameters.AddWithValue("@orderId", orderId);
                        rewardCmd.Parameters.AddWithValue("@customerId", customerId);
                        rewardCmd.ExecuteNonQuery();
                    }

                    // Persist order id BEFORE commit so a crash after commit still knows the id.
                    pending = BuildPendingCheckpoint(PendingSaleStage.DbCommitted, orderId);
                    PendingSaleStore.Save(pending);

                    transaction.Commit();

                    ClosingCashStore.SyncTodaysSavedClosing();

                    pending.Stage = PendingSaleStage.PrintStarted;
                    PendingSaleStore.Save(pending);

                    try
                    {
                        PrinterRouting.PrintReceiptOrReturn(printDocument);
                    }
                    catch (Exception printEx)
                    {
                        MessageBox.Show(
                            "Order saved (ID: " + orderId + "), but print failed:\n" + printEx.Message +
                            "\n\nApp dubara khologe to reprint resume ho sakta hai.");
                        // Keep pending (DbCommitted/PrintStarted) for resume reprint.
                        return true;
                    }

                    PendingSaleStore.Clear();
                    MessageBox.Show("Order Saved Successfully ✅\nOrder ID: " + orderId);
                    ResetBill();
                    return true;
                }
                catch (Exception ex)
                {
                    try { transaction.Rollback(); } catch { }
                    // Roll back clears DB; keep PrintClicked snapshot (order id cleared) for retry.
                    try
                    {
                        pending = BuildPendingCheckpoint(PendingSaleStage.PrintClicked, 0);
                        PendingSaleStore.Save(pending);
                    }
                    catch { }

                    MessageBox.Show("Save failed: " + ex.Message);
                    return false;
                }
            }
        }

        private PendingSaleCheckpoint BuildPendingCheckpoint(PendingSaleStage stage, int orderId)
        {
            var checkpoint = new PendingSaleCheckpoint
            {
                Stage = stage,
                OrderId = orderId,
                StartedAtUtc = DateTime.UtcNow,
                Mobile = txtMobile.Text.Trim(),
                FirstName = txtName.Text.Trim(),
                Surname = txtSurname.Text.Trim(),
                PaymentMethod = cmbPaymentMethod?.Text?.Trim() ?? "Cash",
                RewardApplied = rewardApplied,
                RewardDiscountPercent = rewardDiscountPercent,
                MembershipName = currentMembership ?? "",
                CurrentCustomerId = currentCustomerId,
                CurrentCustomerIsStaff = currentCustomerIsStaff,
                GrandTotal = grandTotal,
                TotalTaxable = totaltaxableamount,
                TotalGst = totalgst,
                CouponCode = appliedCouponCode ?? "",
                CouponDiscount = appliedCouponDiscount
            };

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;
                if (row.Cells[0].Value == null)
                    continue;

                checkpoint.Items.Add(new PendingSaleLine
                {
                    ItemName = row.Cells[0].Value?.ToString() ?? "",
                    Discount = GetCellDecimal(row, 1),
                    Size = row.Cells[2].Value?.ToString() ?? "",
                    Price = GetCellDecimal(row, 3),
                    Qty = int.TryParse(row.Cells[4].Value?.ToString(), out int q) ? q : 0,
                    Gross = GetCellDecimal(row, 5),
                    Taxable = GetCellDecimal(row, 6),
                    Gst = GetCellDecimal(row, 7),
                    Net = GetCellDecimal(row, 8),
                    GstPercent = GetCellDecimal(row, "GSTPercent"),
                    ItemCode = row.Cells["Item_Code"].Value?.ToString() ?? "",
                    ItemId = int.TryParse(row.Cells["Item_Id"].Value?.ToString(), out int id) ? id : 0,
                    Color = row.Cells["Color"].Value?.ToString() ?? "",
                    DiscountManual = IsManualDiscountRow(row),
                    AutoDiscount = GetCellDecimal(row, "Auto_Discount"),
                    ManualDiscount = GetCellDecimal(row, "Manual_Discount"),
                    RewardDiscount = GetCellDecimal(row, "Reward_Discount")
                });
            }

            return checkpoint;
        }

        private void RestoreFromPending(PendingSaleCheckpoint pending)
        {
            isLoadingHoldBill = true;
            try
            {
                dgvRight.Rows.Clear();

                txtMobile.Text = pending.Mobile ?? "";
                txtName.Text = pending.FirstName ?? "";
                txtSurname.Text = pending.Surname ?? "";
                if (cmbPaymentMethod != null && !string.IsNullOrWhiteSpace(pending.PaymentMethod))
                {
                    int idx = cmbPaymentMethod.FindStringExact(pending.PaymentMethod);
                    if (idx >= 0)
                        cmbPaymentMethod.SelectedIndex = idx;
                    else
                        cmbPaymentMethod.Text = pending.PaymentMethod;
                }

                rewardApplied = pending.RewardApplied;
                rewardDiscountPercent = pending.RewardDiscountPercent;
                currentMembership = pending.MembershipName ?? "";
                lastRewardMobile = pending.Mobile ?? "";
                currentCustomerId = pending.CurrentCustomerId;
                currentCustomerIsStaff = pending.CurrentCustomerIsStaff;
                lastOrderId = pending.OrderId;
                grandTotal = pending.GrandTotal;
                totaltaxableamount = pending.TotalTaxable;
                totalgst = pending.TotalGst;
                if (txtCouponCode != null)
                    txtCouponCode.Text = pending.CouponCode ?? "";

                foreach (PendingSaleLine item in pending.Items)
                {
                    if (item.Qty <= 0)
                        continue;

                    dgvRight.Rows.Add(
                        item.ItemName,
                        item.Discount,
                        item.Size,
                        item.Price,
                        item.Qty,
                        item.Gross,
                        item.Taxable,
                        item.Gst,
                        item.Net,
                        item.GstPercent,
                        item.ItemCode,
                        item.ItemId,
                        item.Color,
                        item.DiscountManual ? 1 : 0,
                        item.AutoDiscount,
                        item.ManualDiscount,
                        item.RewardDiscount);
                }

                lblGrandTotal.Text = "Grand Total: " + grandTotal.ToString("0.00");
                CalculateReturnAmount();
            }
            finally
            {
                isLoadingHoldBill = false;
            }

            RecalculateTotals();
        }

        private bool OrderExistsInDb(int orderId)
        {
            if (orderId <= 0)
                return false;

            try
            {
                using MySqlConnection conn = DB.GetConnection();
                conn.Open();
                using MySqlCommand cmd = new MySqlCommand(
                    "SELECT COUNT(*) FROM inv_orders WHERE id=@id",
                    conn);
                cmd.Parameters.AddWithValue("@id", orderId);
                object? result = cmd.ExecuteScalar();
                return result != null && Convert.ToInt32(result) > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Crash recovery for incomplete Print/Save only.
        /// Pending file is created only after Print click — not while building the cart.
        /// </summary>
        private void TryResumePendingSaleOnStartup()
        {
            if (pendingResumeChecked)
                return;
            pendingResumeChecked = true;

            if (!PendingSaleStore.Exists())
                return;

            PendingSaleCheckpoint? pending = PendingSaleStore.Load();
            if (pending == null || pending.Items == null || pending.Items.Count == 0)
            {
                if (pending != null)
                    PendingSaleStore.Clear();
                return;
            }

            bool orderInDb = OrderExistsInDb(pending.OrderId);

            string msg;
            if (orderInDb)
            {
                msg =
                    "Incomplete bill print found.\n\n" +
                    $"Order ID: {pending.OrderId}\n" +
                    $"Amount: ₹{pending.GrandTotal:N2}\n" +
                    $"Stage: saved in DB, print not finished.\n\n" +
                    "Reprint now?\n\n" +
                    "Yes = reprint  |  No = discard resume (order already in DB)";
            }
            else
            {
                msg =
                    "Incomplete bill found (Print was clicked, save not finished).\n\n" +
                    $"Items: {pending.Items.Count}\n" +
                    $"Amount: ₹{pending.GrandTotal:N2}\n\n" +
                    "Continue save & print now?\n\n" +
                    "Yes = retry  |  No = discard bill";
            }

            DialogResult dr = MessageBox.Show(
                msg,
                "Resume Bill",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (dr != DialogResult.Yes)
            {
                PendingSaleStore.Clear();
                return;
            }

            RestoreFromPending(pending);

            if (orderInDb)
            {
                lastOrderId = pending.OrderId;
                try
                {
                    ConfigureReceiptPaperSize();
                    PrinterRouting.ApplyReceiptReturnPrinter(printDocument);
                    if (!printDocument.PrinterSettings.IsValid)
                    {
                        MessageBox.Show(
                            "Order is already saved (ID: " + pending.OrderId +
                            "), but no valid printer.\nPending kept — fix printer and open Receipt again.");
                        return;
                    }

                    pending.Stage = PendingSaleStage.PrintStarted;
                    PendingSaleStore.Save(pending);
                    PrinterRouting.PrintReceiptOrReturn(printDocument);
                    PendingSaleStore.Clear();
                    MessageBox.Show("Reprint done ✅\nOrder ID: " + pending.OrderId);
                    ResetBill();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Reprint failed: " + ex.Message +
                        "\nOrder already in DB. Open Receipt again to retry reprint.");
                }
            }
            else
            {
                // Not in DB — full save+print retry from restored cart.
                btnPrint.Enabled = false;
                try
                {
                    bool ok = SaveSaleAndPrint();
                    if (!ok)
                    {
                        MessageBox.Show(
                            "Resume save/print incomplete. Pending bill kept — try Print again or restart app.");
                    }
                }
                finally
                {
                    UpdateActionButtonsState();
                }
            }
        }

        private bool HasInternetConnection()
        {
            if (!NetworkInterface.GetIsNetworkAvailable())
                return false;

            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
                using var request = new HttpRequestMessage(HttpMethod.Get, "http://clients3.google.com/generate_204");
                using HttpResponseMessage response = client.Send(request);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        private bool RevalidateStockBeforeSave(MySqlConnection conn, out string error)
        {
            error = "";
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                string itemCode = row.Cells["Item_Code"].Value?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(itemCode))
                {
                    error = "Item code missing in one row. Please remove and rescan.";
                    return false;
                }

                if (!int.TryParse(row.Cells[4].Value?.ToString(), out int qty) || qty <= 0)
                {
                    error = "Invalid quantity detected. Please update quantity and try again.";
                    return false;
                }

                using var cmd = new MySqlCommand(
                    "SELECT s.quantity FROM inv_items_master i LEFT JOIN inv_stock s ON LOWER(TRIM(i.item_code))=LOWER(TRIM(s.item_code)) WHERE i.item_code=@code LIMIT 1",
                    conn);
                cmd.Parameters.AddWithValue("@code", itemCode);
                object result = cmd.ExecuteScalar();

                if (result == null || result == DBNull.Value)
                {
                    error = $"Item '{itemCode}' not found or stock entry missing. Please rescan.";
                    return false;
                }

                if (!int.TryParse(result.ToString(), out int availableQty))
                {
                    error = $"Invalid stock quantity for item '{itemCode}'. Please try again.";
                    return false;
                }

                if (availableQty < qty)
                {
                    error = $"Stock not enough for item '{itemCode}'. Available: {availableQty}, Selected: {qty}.";
                    return false;
                }
            }

            return true;
        }

        private int GetOrCreateCustomer(MySqlConnection conn, MySqlTransaction transaction)
        {
            // 👉 WALK-IN CUSTOMER (no mobile)
            if (string.IsNullOrWhiteSpace(txtMobile.Text))
            {
                MySqlCommand insertWalkIn = new MySqlCommand(
                    @"INSERT INTO inv_customers(first_name, sur_name, phone, status, date_added)
              VALUES('Walk-in', 'Customer', NULL, 1, NOW());
              SELECT LAST_INSERT_ID();",
                    conn, transaction);

                object walkInId = insertWalkIn.ExecuteScalar();
                if (walkInId == null || !int.TryParse(walkInId.ToString(), out int createdWalkInId))
                    throw new Exception("Failed to create walk-in customer id.");
                return createdWalkInId;
            }

            // 👉 EXISTING CUSTOMER CHECK
            MySqlCommand checkCmd = new MySqlCommand(
                "SELECT id FROM inv_customers WHERE phone=@phone LIMIT 1",
                conn, transaction);

            checkCmd.Parameters.AddWithValue("@phone", txtMobile.Text.Trim());

            object result = checkCmd.ExecuteScalar();

            if (result != null)
            {
                if (!int.TryParse(result.ToString(), out int existingCustomerId))
                    throw new Exception("Invalid customer id found for this mobile.");
                return existingCustomerId;
            }

            // 👉 NEW CUSTOMER INSERT
            MySqlCommand insertCmd = new MySqlCommand(
            @"INSERT INTO inv_customers
                (
                    first_name,
                    sur_name,
                    phone,
                    status,
                    reward_last_order_id,
                    date_added
                )
                VALUES
                (
                    @name,
                    @surname,
                    @phone,
                    1,
                    0,
                    NOW()
                );

                SELECT LAST_INSERT_ID();",
            conn,
            transaction);

            insertCmd.Parameters.AddWithValue("@name", txtName.Text.Trim());
            insertCmd.Parameters.AddWithValue("@surname", txtSurname.Text.Trim());
            insertCmd.Parameters.AddWithValue("@phone", txtMobile.Text.Trim());

            object insertedCustomerId = insertCmd.ExecuteScalar();

            if (insertedCustomerId == null ||
                !int.TryParse(insertedCustomerId.ToString(), out int newCustomerId))
            {
                throw new Exception("Failed to create customer id.");
            }

            return newCustomerId;
        }

        private int InsertOrder(
    MySqlConnection conn,
    MySqlTransaction transaction,
    int customerId)
        {
            decimal subtotal = 0;      // Taxable Total
            decimal tax = 0;           // GST Total
            decimal totalDiscount = 0; // Discount Total

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                if (!decimal.TryParse(
                        row.Cells[5].Value?.ToString(),
                        out decimal gross))
                {
                    throw new Exception(
                        "Invalid gross amount found while saving order.");
                }

                if (!decimal.TryParse(
                        row.Cells[6].Value?.ToString(),
                        out decimal taxable))
                {
                    throw new Exception(
                        "Invalid taxable amount found while saving order.");
                }

                if (!decimal.TryParse(
                        row.Cells[7].Value?.ToString(),
                        out decimal gst))
                {
                    throw new Exception(
                        "Invalid GST amount found while saving order.");
                }

                subtotal += taxable;
                tax += gst;

                decimal discountAmount =
                    Round2(gross - (taxable + gst));

                totalDiscount += discountAmount;
            }

            subtotal = Round2(subtotal);
            tax = Round2(tax);
            totalDiscount = Round2(totalDiscount + appliedCouponDiscount);

            using MySqlCommand cmd = new MySqlCommand(@"
        INSERT INTO inv_orders
        (
            customer_id,
            subtotal,
            total_discount,
            total_tax,
            grand_total,
            payment_method,
            coupon_code,
            coupon_discount,
            coupon_allocated,
            created_by,
            date_added
        )
        VALUES
        (
            @cid,
            @sub,
            @discount,
            @tax,
            @grand,
            @pmethod,
            @couponCode,
            @couponDiscount,
            @couponAllocated,
            @createdBy,
            NOW()
        );

        SELECT LAST_INSERT_ID();",
                conn,
                transaction);

            cmd.Parameters.AddWithValue("@cid", customerId);

            cmd.Parameters.AddWithValue("@sub", subtotal);

            cmd.Parameters.AddWithValue(
                "@discount",
                totalDiscount);

            cmd.Parameters.AddWithValue("@tax", tax);

            cmd.Parameters.AddWithValue(
                "@grand",
                grandTotal);

            cmd.Parameters.AddWithValue(
                "@pmethod",
                (cmbPaymentMethod?.Text ?? "Cash").Trim());

            cmd.Parameters.AddWithValue(
                "@couponCode",
                string.IsNullOrWhiteSpace(appliedCouponCode) ? DBNull.Value : appliedCouponCode);

            // Percent coupon is already inside each unit's discount and net.
            // Mark it allocated so a return refunds that same per-quantity
            // share and does not cut a second bill-level coupon.
            bool couponInsideEachUnit = SpecialPercentOwnsLines();

            cmd.Parameters.AddWithValue(
                "@couponDiscount",
                couponInsideEachUnit ? 0m : appliedCouponDiscount);

            cmd.Parameters.AddWithValue(
                "@couponAllocated",
                couponInsideEachUnit || appliedCouponDiscount > 0 ? 1 : 0);

            cmd.Parameters.AddWithValue(
                "@createdBy",
                string.IsNullOrWhiteSpace(
                    LoginForm.LoggedInUser)
                        ? "Unknown"
                        : LoginForm.LoggedInUser);

            object orderIdObj =
                cmd.ExecuteScalar();

            if (orderIdObj == null ||
                !int.TryParse(
                    orderIdObj.ToString(),
                    out int orderId))
            {
                throw new Exception(
                    "Failed to create order id.");
            }

            return orderId;
        }

        private void InsertOrderDetails(
    MySqlConnection conn,
    MySqlTransaction transaction,
    int orderId)
        {
            decimal[] couponShares = BuildSaleCouponShares();
            int shareIndex = 0;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;

                string itemCode =
                    row.Cells["Item_Code"].Value?.ToString() ?? "";

                if (string.IsNullOrWhiteSpace(itemCode))
                    throw new Exception(
                        "Item code missing while saving order details.");

                object itemIdObj = row.Cells["Item_Id"].Value;

                if (itemIdObj == null ||
                    string.IsNullOrWhiteSpace(itemIdObj.ToString()))
                {
                    throw new Exception(
                        $"Item id missing for item code: {itemCode}");
                }

                if (!int.TryParse(itemIdObj.ToString(), out int itemId))
                {
                    throw new Exception(
                        $"Invalid item id for item code: {itemCode}");
                }

                if (!int.TryParse(
                        row.Cells[4].Value?.ToString(),
                        out int qty) ||
                    qty <= 0)
                {
                    throw new Exception(
                        $"Invalid quantity for item code: {itemCode}");
                }

                decimal.TryParse(
                    row.Cells[1].Value?.ToString(),
                    out decimal discountPercent);

                if (!decimal.TryParse(
                        row.Cells[3].Value?.ToString(),
                        out decimal price) ||

                    !decimal.TryParse(
                        row.Cells[5].Value?.ToString(),
                        out decimal gross) ||

                    !decimal.TryParse(
                        row.Cells[6].Value?.ToString(),
                        out decimal taxable) ||

                    !decimal.TryParse(
                        row.Cells[7].Value?.ToString(),
                        out decimal gst) ||

                    !decimal.TryParse(
                        row.Cells[8].Value?.ToString(),
                        out decimal net))
                {
                    throw new Exception(
                        $"Invalid amount values for item code: {itemCode}");
                }

                decimal discountAmount =
                    Round2(gross - (taxable + gst));

                decimal couponShare = shareIndex < couponShares.Length
                    ? couponShares[shareIndex]
                    : 0m;
                shareIndex++;

                CouponCalculations.CouponAdjustedLine adjusted =
                    CouponCalculations.AddCouponToLine(
                        discountAmount,
                        taxable,
                        gst,
                        net,
                        couponShare);
                discountAmount = adjusted.DiscountAmount;
                taxable = adjusted.TaxableAmount;
                gst = adjusted.GstAmount;
                net = adjusted.NetAmount;
                couponShare = adjusted.CouponShare;

                using MySqlCommand cmd = new MySqlCommand(@"
            INSERT INTO inv_order_details
            (
                order_id,
                item_id,
                qty,
                selling_price,
                gross_amount,
                discount_percent,
                discount_amount,
                taxable_amount,
                gst_amount,
                net_amount,
                coupon_share
            )
            VALUES
            (
                @oid,
                @iid,
                @qty,
                @price,
                @gross,
                @discountPercent,
                @discountAmount,
                @taxable,
                @gst,
                @net,
                @couponShare
            )",
                    conn,
                    transaction);

                cmd.Parameters.AddWithValue("@oid", orderId);
                cmd.Parameters.AddWithValue("@iid", itemId);
                cmd.Parameters.AddWithValue("@qty", qty);
                cmd.Parameters.AddWithValue("@price", price);
                cmd.Parameters.AddWithValue("@gross", gross);

                cmd.Parameters.AddWithValue("@discountPercent", discountPercent);

                cmd.Parameters.AddWithValue(
                    "@discountAmount",
                    discountAmount);

                cmd.Parameters.AddWithValue(
                    "@taxable",
                    taxable);

                cmd.Parameters.AddWithValue(
                    "@gst",
                    gst);

                cmd.Parameters.AddWithValue(
                    "@net",
                    net);

                cmd.Parameters.AddWithValue(
                    "@couponShare",
                    couponShare);

                cmd.ExecuteNonQuery();

                UpdateStock(
                    conn,
                    transaction,
                    itemCode,
                    qty);
            }

            if (appliedCouponDiscount <= 0)
                return;

            using MySqlCommand sync = new MySqlCommand(@"
                UPDATE inv_orders
                SET
                    subtotal = (
                        SELECT IFNULL(SUM(taxable_amount),0)
                        FROM inv_order_details
                        WHERE order_id = @id),
                    total_tax = (
                        SELECT IFNULL(SUM(gst_amount),0)
                        FROM inv_order_details
                        WHERE order_id = @id),
                    total_discount = (
                        SELECT IFNULL(SUM(discount_amount),0)
                        FROM inv_order_details
                        WHERE order_id = @id)
                WHERE id = @id", conn, transaction);
            sync.Parameters.AddWithValue("@id", orderId);
            sync.ExecuteNonQuery();
        }

        private void SumCouponAdjustedTotals(out decimal taxableTotal, out decimal gstTotal, out decimal netTotal)
        {
            taxableTotal = 0m;
            gstTotal = 0m;
            netTotal = 0m;
            decimal[] shares = BuildSaleCouponShares();
            int shareIndex = 0;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;

                if (!decimal.TryParse(row.Cells[5].Value?.ToString(), out decimal gross) ||
                    !decimal.TryParse(row.Cells[6].Value?.ToString(), out decimal taxable) ||
                    !decimal.TryParse(row.Cells[7].Value?.ToString(), out decimal gst) ||
                    !decimal.TryParse(row.Cells[8].Value?.ToString(), out decimal net))
                {
                    continue;
                }

                decimal share = shareIndex < shares.Length ? shares[shareIndex] : 0m;
                shareIndex++;
                CouponCalculations.CouponAdjustedLine adjusted = CouponCalculations.AddCouponToLine(
                    Round2(gross - (taxable + gst)),
                    taxable,
                    gst,
                    net,
                    share);
                taxableTotal += adjusted.TaxableAmount;
                gstTotal += adjusted.GstAmount;
                netTotal += adjusted.NetAmount;
            }

            taxableTotal = Round2(taxableTotal);
            gstTotal = Round2(gstTotal);
            netTotal = Round2(netTotal);
        }

        private decimal[] BuildSaleCouponShares()
        {
            var quantities = new List<int>();
            var nets = new List<decimal>();
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;

                int.TryParse(row.Cells[4].Value?.ToString(), out int qty);
                decimal.TryParse(row.Cells[8].Value?.ToString(), out decimal net);
                if (IsManualDiscountRow(row))
                {
                    quantities.Add(0);
                    nets.Add(0m);
                }
                else
                {
                    quantities.Add(qty);
                    nets.Add(net);
                }
            }

            if (appliedCouponDiscount <= 0 || quantities.Count == 0)
                return new decimal[quantities.Count];

            return CouponCalculations.AllocateEvenByItem(
                appliedCouponDiscount,
                quantities.ToArray(),
                nets.ToArray());
        }

        private void UpdateStock(MySqlConnection conn, MySqlTransaction transaction, string itemCode, int qty)
        {
            string query = @"UPDATE inv_stock 
                     SET quantity = quantity - @qty,
                         last_updated = NOW()
                     WHERE item_code = @code AND quantity >= @qty";

            MySqlCommand cmd = new MySqlCommand(query, conn, transaction);

            cmd.Parameters.AddWithValue("@qty", qty);
            cmd.Parameters.AddWithValue("@code", itemCode);

            int affectedRows = cmd.ExecuteNonQuery();
            if (affectedRows == 0)
                throw new Exception($"Stock update failed for item {itemCode}. Please recheck available quantity.");
        }

        private void CheckRewardIfQuantityChanged(int newQty)
        {
            if (qtyBeforeEdit == newQty)
                return;

            MaybeCheckRewardDiscount();
        }

        private void DgvRight_CellParsing(object sender, DataGridViewCellParsingEventArgs e)
        {
            if (e.ColumnIndex != 1)
                return;

            if (!decimal.TryParse(Convert.ToString(e.Value), out decimal discount))
                return;

            if (discount > 100m)
            {
                discount = 100m;
                MessageBox.Show("Discount cannot be more than 100%.");
            }
            else if (discount < 0m)
            {
                discount = 0m;
            }

            e.Value = discount;
            e.ParsingApplied = true;
        }

        private void DgvRight_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            qtyBeforeEdit = null;
            discountBeforeEdit = null;
            if (e.RowIndex < 0 || e.RowIndex >= dgvRight.Rows.Count)
                return;

            if (e.ColumnIndex == 1)
                discountBeforeEdit = GetCellDecimal(dgvRight.Rows[e.RowIndex], 1);

            if (e.ColumnIndex != 4)
                return;

            if (int.TryParse(dgvRight.Rows[e.RowIndex].Cells[4].Value?.ToString(), out int qty))
                qtyBeforeEdit = qty;
        }

        private void DgvRight_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (e.ColumnIndex == 4 || e.ColumnIndex == 1)
            {
                if (e.RowIndex < 0 || e.RowIndex >= dgvRight.Rows.Count)
                    return;

                DataGridViewRow row = dgvRight.Rows[e.RowIndex];
                if (row.IsNewRow)
                    return;

                if (e.ColumnIndex == 1)
                    row.Cells[1].Value = ClampDiscount(GetCellDecimal(row, 1));

                if (row.Cells[4].Value == null)
                {
                    row.Cells[4].Value = 1;
                    RecalculateRowAmounts();
                    if (e.ColumnIndex == 4)
                        CheckRewardIfQuantityChanged(1);
                    return;
                }

                int qty;

                if (!int.TryParse(row.Cells[4].Value.ToString(), out qty))
                {
                    MessageBox.Show("Invalid Quantity");
                    row.Cells[4].Value = 1;
                    RecalculateRowAmounts();
                    if (e.ColumnIndex == 4)
                        CheckRewardIfQuantityChanged(1);
                    return;
                }

                if (qty <= 0)
                {
                    dgvRight.Rows.RemoveAt(e.RowIndex);
                    RecalculateTotals();
                    MaybeCheckRewardDiscount();
                    return;
                }

                string itemCode = row.Cells["Item_Code"].Value?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(itemCode))
                {
                    MessageBox.Show("Item code missing in this row. Please remove and rescan.");
                    return;
                }

                decimal refreshedAutoDiscount = GetCellDecimal(row, "Auto_Discount");

                // 🔥 STOCK CHECK (same as before)
                using (MySqlConnection conn = DB.GetConnection())
                {
                    conn.Open();

                    string query = "SELECT quantity FROM inv_stock WHERE item_code=@code LIMIT 1";
                    MySqlCommand cmd = new MySqlCommand(query, conn);
                    cmd.Parameters.AddWithValue("@code", itemCode);

                    object result = cmd.ExecuteScalar();

                    if (result == null)
                    {
                        MessageBox.Show("Stock not found ❌");
                        row.Cells[4].Value = 1;
                        RecalculateRowAmounts();
                        if (e.ColumnIndex == 4)
                            CheckRewardIfQuantityChanged(1);
                        return;
                    }

                    if (!int.TryParse(result?.ToString(), out int availableQty))
                    {
                        MessageBox.Show("Stock quantity invalid for this item ❌");
                        return;
                    }

                    if (qty > availableQty)
                    {
                        MessageBox.Show($"Only {availableQty} items available ❌");

                        if (availableQty <= 0)
                        {
                            dgvRight.Rows.RemoveAt(e.RowIndex);
                            RecalculateTotals();
                            MaybeCheckRewardDiscount();
                            return;
                        }

                        // Cap qty, then use the same discount/amount path as a normal edit
                        // (manual lock + auto + reward). Do not early-return with stale calc.
                        qty = availableQty;
                        row.Cells[4].Value = qty;
                    }

                    refreshedAutoDiscount = GetAutoDiscountPercent(conn, itemCode, currentCustomerIsStaff);
                }

                // 🔥 ✅ CORRECT CALCULATION (same as LoadItem)
                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    MessageBox.Show("Price/GST data invalid. Please rescan item.");
                    return;
                }

                if (e.ColumnIndex != 1 && SpecialPercentOwnsLines())
                {
                    decimal couponPercent = CouponShownPercent();
                    if (IsManualDiscountRow(row))
                    {
                        KeepSaleDiscountFixed(row);
                    }
                    else
                    {
                        decimal lineReward = ClampDiscount(RowRewardPercent(row));
                        row.Cells["Manual_Discount"].Value = 0m;
                        row.Cells["Reward_Discount"].Value = lineReward;
                        row.Cells[1].Value = couponPercent;
                    }
                    ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
                    RecalculateTotals();
                    if (e.ColumnIndex == 4)
                        CheckRewardIfQuantityChanged(qty);
                    return;
                }

                decimal typed = ClampDiscount(GetCellDecimal(row, 1));
                bool editingDiscount = e.ColumnIndex == 1;
                decimal rewardPart = rewardApplied ? rewardDiscountPercent : 0m;
                decimal couponPart = SpecialPercentOwnsLines() ? specialCouponPercent : 0m;
                bool wasManual = IsManualDiscountRow(row);
                decimal storedManual = GetCellDecimal(row, "Manual_Discount");

                if (editingDiscount)
                {
                    // A typed percent replaces mall, including 0. Reward and a percent
                    // coupon stay on top, so the line cannot fall below those two.
                    // Leaving a mall line unchanged does not lock it.
                    bool overwrite = CouponSaleMath.ManualOverwrite(
                        typed,
                        discountBeforeEdit ?? typed,
                        wasManual,
                        storedManual,
                        out decimal manualBase);

                    if (!overwrite)
                    {
                        row.Cells["Discount_Manual"].Value = 0;
                        row.Cells["Auto_Discount"].Value = refreshedAutoDiscount;
                        row.Cells["Manual_Discount"].Value = 0m;
                        row.Cells["Reward_Discount"].Value = rewardPart;
                        decimal mallPart = couponPart > 0m ? 0m : refreshedAutoDiscount;
                        row.Cells[1].Value = ClampDiscount(mallPart + rewardPart + couponPart);
                    }
                    else
                    {
                        row.Cells["Discount_Manual"].Value = 1;
                        row.Cells["Auto_Discount"].Value = 0m;
                        row.Cells["Manual_Discount"].Value = manualBase;
                        row.Cells["Reward_Discount"].Value = 0m;
                        row.Cells[1].Value = manualBase;
                    }

                    ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
                    RecalculateTotals();
                    return;
                }

                decimal rewardDiscount = rewardApplied ? rewardDiscountPercent : GetCellDecimal(row, "Reward_Discount");
                bool isManual = IsManualDiscountRow(row);
                if (isManual)
                    KeepSaleDiscountFixed(row);
                else
                    SetDiscountBreakdown(row, refreshedAutoDiscount, 0, rewardDiscount);
                if (SpecialPercentOwnsLines() && !isManual)
                    row.Cells[1].Value = CouponShownPercent();

                ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
                RecalculateTotals();
                if (e.ColumnIndex == 4)
                    CheckRewardIfQuantityChanged(qty);
            }
        }

        /// <summary>
        /// Writes gross / taxable / GST / net for one cart row from price, GST%, discount%, qty.
        /// </summary>
        private void ApplyLineAmountsToRow(
            DataGridViewRow row,
            decimal price,
            decimal gstPercent,
            decimal discountPercent,
            int qty)
        {
            CalculateLineAmounts(
                price,
                gstPercent,
                discountPercent,
                qty,
                out decimal subtotal,
                out decimal gstAmount,
                out decimal total);

            row.Cells[4].Value = qty;
            row.Cells[5].Value = Round2(price * qty);
            row.Cells[6].Value = subtotal;
            row.Cells[7].Value = gstAmount;
            row.Cells[8].Value = total;
        }

        private void BtnReset_Click(object sender, EventArgs e)
        {
            DialogResult result = MessageBox.Show(
                "Reset current bill?",
                "Confirm",
                MessageBoxButtons.YesNo);

            if (result != DialogResult.Yes)
                return;

            PendingSaleStore.Clear();
            lastScanRowIndex = -1;
            dgvRight.Rows.Clear();
            draftScans.Clear();
            UpdateDraftVisibility();

            grandTotal = 0;
            totaltaxableamount = 0;
            totalgst = 0;

            itemsGrandTotal = 0;
            appliedCouponDiscount = 0;
            appliedCouponCode = "";
            specialPercentActive = false;
            specialCouponPercent = 0;
            ShowGrandTotal();

            txtMobile.Clear();
            txtName.Clear();
            txtSurname.Clear();
            if (cmbPaymentMethod != null)
                cmbPaymentMethod.SelectedIndex = 0;

            currentCustomerId = 0;
            currentCustomerIsStaff = false;
            rewardApplied = false;
            rewardDiscountPercent = 0;
            rewardPurchaseAmount = 0;
            lastRewardMobile = "";
            lastRewardCheckMobile = "";
            lastRewardCheckGrandTotal = -1;

            if (txtCouponCode != null)
                txtCouponCode.Clear();
            if (lblCoupon != null)
                lblCoupon.Text = "Coupon";

            txtBarcode.Focus();
        }

        private void ResetBill()
        {
            lastScanRowIndex = -1;
            dgvRight.Rows.Clear();

            grandTotal = 0;
            totaltaxableamount = 0;
            totalgst = 0;

            itemsGrandTotal = 0;
            appliedCouponDiscount = 0;
            appliedCouponCode = "";
            specialPercentActive = false;
            specialCouponPercent = 0;
            ShowGrandTotal();

            txtMobile.Clear();
            txtName.Clear();
            txtSurname.Clear();
            if (cmbPaymentMethod != null)
                cmbPaymentMethod.SelectedIndex = 0;

            currentCustomerId = 0;
            currentCustomerIsStaff = false;

            rewardApplied = false;
            rewardDiscountPercent = 0;
            rewardPurchaseAmount = 0;
            lastRewardMobile = "";
            lastRewardCheckMobile = "";
            lastRewardCheckGrandTotal = -1;
            currentMembership = "";

            if (txtCouponCode != null)
                txtCouponCode.Clear();
            if (lblCoupon != null)
                lblCoupon.Text = "Coupon";

            txtBarcode.Focus();
        }

        private bool ValidateBill()
        {
            if (DraftBlocksBill(showMessage: true))
                return false;

            // Always recompute from current lines before save/print checks.
            RecalculateTotals();
            EnsureAppliedRewardStillEligible();

            int validRowCount = 0;
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (!row.IsNewRow && row.Cells[0].Value != null)
                    validRowCount++;
            }

            if (validRowCount == 0)
            {
                MessageBox.Show("Please scan at least one item.");
                txtBarcode.Focus();
                return false;
            }

            string mobile = txtMobile.Text.Trim();
            if (!string.IsNullOrWhiteSpace(mobile) && !IsValidMobile(mobile))
            {
                MessageBox.Show("Enter valid 10 digit mobile number.");
                txtMobile.Focus();
                return false;
            }

            if (cmbPaymentMethod == null || string.IsNullOrWhiteSpace(cmbPaymentMethod.Text))
            {
                MessageBox.Show("Please select payment method.");
                cmbPaymentMethod?.Focus();
                return false;
            }

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                if (row.Cells[4].Value == null || string.IsNullOrWhiteSpace(row.Cells[4].Value.ToString()))
                {
                    MessageBox.Show("Invalid quantity detected.");
                    return false;
                }

                int qty;

                if (!int.TryParse(row.Cells[4].Value.ToString(), out qty))
                {
                    MessageBox.Show("Invalid quantity.");
                    return false;
                }

                if (qty <= 0)
                {
                    MessageBox.Show("Quantity must be greater than 0.");
                    return false;
                }

                if (row.Cells["Item_Code"].Value == null || string.IsNullOrWhiteSpace(row.Cells["Item_Code"].Value.ToString()))
                {
                    MessageBox.Show("Item code missing in one row. Please remove and rescan.");
                    return false;
                }

                if (row.Cells["Item_Id"].Value == null || string.IsNullOrWhiteSpace(row.Cells["Item_Id"].Value.ToString()))
                {
                    MessageBox.Show("Item id missing in one row. Please remove and rescan.");
                    return false;
                }

                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !decimal.TryParse(row.Cells[5].Value?.ToString(), out decimal gross) ||
                    !decimal.TryParse(row.Cells[6].Value?.ToString(), out decimal taxable) ||
                    !decimal.TryParse(row.Cells[7].Value?.ToString(), out decimal gst) ||
                    !decimal.TryParse(row.Cells[8].Value?.ToString(), out decimal net) ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    MessageBox.Show("Invalid amount data detected in bill.");
                    return false;
                }

                decimal discount = GetCellDecimal(row, 1);

                if (price < 0 || gross < 0 || taxable < 0 || gst < 0 || net < 0 || discount < 0)
                {
                    MessageBox.Show("Negative amount detected in bill.");
                    return false;
                }

                decimal expectedGross = Round2(price * qty);
                CalculateLineAmounts(
                    price,
                    gstPercent,
                    discount,
                    qty,
                    out decimal expectedTaxable,
                    out decimal expectedGst,
                    out decimal expectedLineNet);

                if (Math.Abs(expectedGross - gross) > 0.01m ||
                    Math.Abs(expectedTaxable - taxable) > 0.01m ||
                    Math.Abs(expectedGst - gst) > 0.01m ||
                    Math.Abs(expectedLineNet - net) > 0.01m)
                {
                    MessageBox.Show(
                        $"Amount mismatch in item: {row.Cells[0].Value}\n" +
                        $"Discount={discount}%\n" +
                        $"Expected Taxable={expectedTaxable}\n" +
                        $"Expected GST={expectedGst}\n" +
                        $"Expected Net={expectedLineNet}\n" +
                        $"Current Taxable={taxable}\n" +
                        $"Current GST={gst}\n" +
                        $"Current Net={net}");
                    return false;
                }

                decimal expectedNet = Round2(taxable + gst);

                if (Math.Abs(expectedNet - net) > 0.01m)
                {
                    MessageBox.Show(
                        $"Amount mismatch.\n" +
                        $"Taxable={taxable}\n" +
                        $"GST={gst}\n" +
                        $"Net={net}\n" +
                        $"Expected={expectedNet}");
                    return false;
                }
            }

            if (!ValidateEnteredCoupon(showMessage: true))
                return false;

            return true;
        }

        private void TxtCouponCode_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
                return;

            e.SuppressKeyPress = true;
            ValidateEnteredCoupon(showMessage: true);
        }

        private void RefreshCouponHint()
        {
            ValidateEnteredCoupon(showMessage: false);
        }

        private bool TryConsumeBarcodeAsCoupon(string barcode)
        {
            string code = CouponCalculations.NormalizeCode(barcode);
            if (string.IsNullOrWhiteSpace(code))
                return false;

            if (!TryLoadCouponRecord(code, out _, out _, out _, out _, out _, out _, out _, out _, out bool found, out _) || !found)
                return false;

            if (txtCouponCode != null)
                txtCouponCode.Text = code;

            ValidateEnteredCoupon(showMessage: true);
            return true;
        }

        private bool ValidateEnteredCoupon(bool showMessage)
        {
            return ApplyValidatedCouponToTotals(showMessage);
        }

        private bool ApplyValidatedCouponToTotals(bool showMessage)
        {
            if (couponApplyBusy)
                return true;

            couponApplyBusy = true;
            try
            {
                return ApplyValidatedCouponCore(showMessage);
            }
            finally
            {
                couponApplyBusy = false;
            }
        }

        private bool ApplyValidatedCouponCore(bool showMessage)
        {
            if (!CouponCalculations.IsOneCouponCode(txtCouponCode?.Text))
            {
                ClearAppliedCouponState();
                if (lblCoupon != null)
                    lblCoupon.Text = "One code";
                UpdatePayableTotal();
                if (showMessage)
                    MessageBox.Show("Ek bill par sirf ek coupon code lagega.");
                return false;
            }

            string code = CouponCalculations.NormalizeCode(txtCouponCode?.Text);
            if (string.IsNullOrWhiteSpace(code))
            {
                ClearAppliedCouponState();
                if (lblCoupon != null)
                    lblCoupon.Text = "Coupon";
                UpdatePayableTotal();
                return true;
            }

            try
            {
                if (!TryLoadCouponRecord(
                    code,
                    out decimal minAmount,
                    out decimal discountAmount,
                    out decimal discountPercent,
                    out string discountType,
                    out DateTime from,
                    out DateTime to,
                    out bool active,
                    out int usesPerPhone,
                    out bool found,
                    out bool forSpecial))
                {
                    ClearAppliedCouponState();
                    UpdatePayableTotal();
                    if (showMessage)
                        MessageBox.Show("Coupon check nahi ho paya.");
                    return !showMessage;
                }

                bool percentOffer = string.Equals(discountType, "percent", StringComparison.OrdinalIgnoreCase);
                decimal offerPercent = CouponSaleMath.CouponOfferPercent(
                    discountType,
                    discountPercent,
                    discountAmount,
                    minAmount);
                _ = forSpecial;

                CouponCheckResult result = CouponCalculations.Evaluate(
                    code,
                    found,
                    DateTime.Today,
                    from,
                    to,
                    active,
                    minAmount,
                    discountAmount,
                    BillNetAtMallAndReward(),
                    percentOffer ? discountPercent : 0m);

                int redeemed = 0;
                if (result.Found && result.Status == "Valid")
                {
                    // Coupon is checked on the mobile. A changed or cleared number
                    // drops the coupon the same way it drops the reward.
                    CouponPhoneGateResult gate = CheckCouponPhone(code, usesPerPhone, to, out redeemed);
                    if (!gate.Allowed)
                    {
                        ClearAppliedCouponState();
                        if (lblCoupon != null)
                            lblCoupon.Text = string.IsNullOrWhiteSpace(gate.Status) ? "Coupon" : gate.Status;
                        UpdatePayableTotal();
                        if (showMessage && !string.IsNullOrWhiteSpace(gate.Message))
                        {
                            MessageBox.Show(gate.Message);
                            txtCouponCode?.Focus();
                        }
                        return false;
                    }
                }

                if (!result.Applied)
                {
                    ClearAppliedCouponState();
                    if (lblCoupon != null)
                    {
                        if (!string.IsNullOrWhiteSpace(result.Status) && result.Status != "Valid")
                            lblCoupon.Text = result.Status;
                        else if (result.MinPurchaseAmount > 0)
                            lblCoupon.Text = $"Min {result.MinPurchaseAmount:0.##}";
                        else
                            lblCoupon.Text = "Coupon";
                    }

                    UpdatePayableTotal();
                    if (showMessage && !string.IsNullOrWhiteSpace(result.Message))
                    {
                        MessageBox.Show(result.Message);
                        txtCouponCode?.Focus();
                    }
                    return false;
                }

                appliedCouponCode = result.Code;
                if (offerPercent > 0m)
                {
                    specialPercentActive = true;
                    specialCouponPercent = ClampDiscount(offerPercent);
                    appliedCouponDiscount = 0;
                    ApplySpecialPercentToAllRows();
                    SumItemTotalsFromGrid();
                }
                else
                {
                    if (specialPercentActive)
                        RestoreMallLineDiscounts();
                    specialPercentActive = false;
                    specialCouponPercent = 0;
                    appliedCouponDiscount = CouponCalculations.ClampRupeeDiscount(
                        result.AppliedDiscount,
                        NonSaleLineNet());
                }

                if (lblCoupon != null)
                {
                    int allowedUses = CouponCustomerAccess.AllowedUses(usesPerPhone);
                    int thisUse = redeemed + 1;
                    string until = to > DateTime.MinValue ? " · until " + to.ToString("dd-MMM-yyyy") : "";
                    string offer = specialPercentActive
                        ? $"{specialCouponPercent:0.##}% off"
                        : appliedCouponDiscount <= 0
                            ? result.Code
                            : result.DiscountPercent > 0
                                ? $"{result.DiscountPercent:0.##}% · ₹{appliedCouponDiscount:0.##} off"
                                : $"₹{appliedCouponDiscount:0.##} off";
                    lblCoupon.Text = offer + " · " + thisUse + " of " + allowedUses + until;
                }

                UpdatePayableTotal();
                return true;
            }
            catch (Exception ex)
            {
                ClearAppliedCouponState();
                UpdatePayableTotal();
                if (showMessage)
                    MessageBox.Show("Coupon check nahi ho paya.\n" + ex.Message);
                return !showMessage;
            }
        }

        private void ClearAppliedCouponState()
        {
            bool restoreMall = specialPercentActive;
            appliedCouponCode = "";
            appliedCouponDiscount = 0;
            specialPercentActive = false;
            specialCouponPercent = 0;
            if (restoreMall)
                RestoreMallLineDiscounts();
        }

        private bool SpecialPercentOwnsLines()
        {
            return specialPercentActive && specialCouponPercent > 0m;
        }

        private decimal CouponShownPercent()
        {
            decimal reward = rewardApplied ? rewardDiscountPercent : 0m;
            return ClampDiscount(CouponSaleMath.CouponLinePercent(specialCouponPercent, reward));
        }

        private decimal NonSaleLineNet()
        {
            if (dgvRight == null)
                return 0m;

            decimal total = 0m;
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null || IsManualDiscountRow(row))
                    continue;
                if (decimal.TryParse(row.Cells[8].Value?.ToString(), out decimal net))
                    total += net;
            }

            return Round2(total);
        }

        /// <summary>
        /// Minimum-purchase check uses mall plus reward, never the coupon percent
        /// already written on the lines.
        /// </summary>
        private decimal BillNetAtMallAndReward()
        {
            if (dgvRight == null)
                return itemsGrandTotal;

            decimal total = 0m;
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;
                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !int.TryParse(row.Cells[4].Value?.ToString(), out int qty) || qty <= 0 ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    continue;
                }

                decimal reward = IsManualDiscountRow(row)
                    ? 0m
                    : rewardApplied ? rewardDiscountPercent : GetCellDecimal(row, "Reward_Discount");
                decimal percent = IsManualDiscountRow(row)
                    ? ClampDiscount(GetCellDecimal(row, "Manual_Discount"))
                    : ClampDiscount(GetCellDecimal(row, "Auto_Discount") + reward);
                CalculateLineAmounts(price, gstPercent, percent, qty, out _, out _, out decimal net);
                total += net;
            }

            return Round2(total);
        }

        private void ApplySpecialPercentToAllRows()
        {
            if (dgvRight == null)
                return;

            decimal percent = CouponShownPercent();
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;
                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !int.TryParse(row.Cells[4].Value?.ToString(), out int qty) || qty <= 0 ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    continue;
                }

                if (IsManualDiscountRow(row))
                {
                    KeepSaleDiscountFixed(row);
                    ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
                    continue;
                }

                decimal rewardPart = ClampDiscount(RowRewardPercent(row));
                row.Cells["Manual_Discount"].Value = 0m;
                row.Cells["Reward_Discount"].Value = rewardPart;
                row.Cells[1].Value = percent;
                ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
            }
        }

        private void RestoreMallLineDiscounts()
        {
            if (dgvRight == null)
                return;

            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;
                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !int.TryParse(row.Cells[4].Value?.ToString(), out int qty) || qty <= 0 ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    continue;
                }

                decimal reward = rewardApplied ? rewardDiscountPercent : GetCellDecimal(row, "Reward_Discount");
                if (IsManualDiscountRow(row))
                    KeepSaleDiscountFixed(row);
                else
                    SetDiscountBreakdown(row, GetCellDecimal(row, "Auto_Discount"), 0, reward);

                ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
            }

            SumItemTotalsFromGrid();
        }

        private void UpdatePayableTotal()
        {
            grandTotal = CouponCalculations.PayableAfterCoupon(itemsGrandTotal, appliedCouponDiscount);
            ShowGrandTotal();
            ShowCouponOffOnEachItem();
            CalculateReturnAmount();
        }

        private void ShowGrandTotal()
        {
            if (lblGrandTotal != null)
                lblGrandTotal.Text = "Grand Total: " + grandTotal.ToString("0.00");
            if (lblBillSteps == null)
                return;

            string steps = BuildBillStepsText();
            lblBillSteps.Text = steps;
            billStepsTip?.SetToolTip(lblBillSteps, steps);
        }

        private string BuildBillStepsText()
        {
            return ReceiptCalculations.SaleSummaryText(ReadSaleCuts());
        }

        private ReceiptCalculations.SaleCuts ReadSaleCuts()
        {
            decimal gross = 0m;
            decimal mall = 0m;
            decimal manual = 0m;
            decimal rewardRupees = 0m;
            decimal couponRupees = 0m;
            decimal rewardPercent = 0m;
            decimal manualPercent = 0m;
            decimal mallPercent = 0m;
            bool manualMixed = false;
            bool mallMixed = false;

            if (dgvRight != null)
            {
                foreach (DataGridViewRow row in dgvRight.Rows)
                {
                    if (row.IsNewRow || row.Cells[0].Value == null)
                        continue;
                    if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                        !int.TryParse(row.Cells[4].Value?.ToString(), out int qty) || qty <= 0)
                    {
                        continue;
                    }

                    bool manualRow = IsManualDiscountRow(row);
                    decimal rowReward = manualRow ? 0m : RowRewardPercent(row);
                    if (rowReward > rewardPercent)
                        rewardPercent = rowReward;
                    bool coupon = SpecialPercentOwnsLines() && !manualRow;
                    decimal rowManualPercent = manualRow ? GetCellDecimal(row, "Manual_Discount") : 0m;
                    decimal rowMallPercent = manualRow || SpecialPercentOwnsLines() ? 0m : GetCellDecimal(row, "Auto_Discount");
                    if (rowManualPercent > 0m)
                    {
                        if (manualPercent == 0m)
                            manualPercent = rowManualPercent;
                        else if (manualPercent != rowManualPercent)
                            manualMixed = true;
                    }
                    if (rowMallPercent > 0m)
                    {
                        if (mallPercent == 0m)
                            mallPercent = rowMallPercent;
                        else if (mallPercent != rowMallPercent)
                            mallMixed = true;
                    }
                    ReceiptCalculations.SplitLineCuts(
                        price,
                        qty,
                        rowMallPercent,
                        rowManualPercent,
                        rowReward,
                        coupon ? specialCouponPercent : 0m,
                        out decimal rowGross,
                        out _,
                        out decimal rowMall,
                        out decimal rowManual,
                        out decimal rowRewardRupees,
                        out decimal rowCoupon);
                    gross += rowGross;
                    mall += rowMall;
                    manual += rowManual;
                    rewardRupees += rowRewardRupees;
                    couponRupees += rowCoupon;
                }
            }

            bool percentCoupon = SpecialPercentOwnsLines();
            decimal shownCoupon = percentCoupon ? couponRupees : appliedCouponDiscount;
            return new ReceiptCalculations.SaleCuts
            {
                Gross = Round2(gross),
                MallRupees = Round2(mall),
                MallPercent = mallMixed ? 0m : mallPercent,
                ManualRupees = Round2(manual),
                ManualPercent = manualMixed ? 0m : manualPercent,
                RewardPercent = rewardPercent,
                RewardRupees = Round2(rewardRupees),
                CouponCode = percentCoupon || appliedCouponDiscount > 0m ? appliedCouponCode : "",
                CouponPercent = percentCoupon ? specialCouponPercent : 0m,
                CouponRupees = Round2(shownCoupon),
                Payable = grandTotal
            };
        }

        private void ShowCouponOffOnEachItem()
        {
            if (dgvRight == null || !dgvRight.Columns.Contains("Coupon_Off"))
                return;

            decimal[] shares = BuildSaleCouponShares();
            int index = 0;
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value == null)
                    continue;

                decimal share = index < shares.Length ? shares[index] : 0m;
                index++;
                row.Cells["Coupon_Off"].Value = share.ToString("0.00");
            }
        }

        private CouponPhoneGateResult CheckCouponPhone(string code, int usesPerPhone, DateTime validTo, out int redeemed)
        {
            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureCouponSchema(conn);
            CouponPhoneUse use = CouponCustomerAccess.ReadUse(conn, code, txtMobile?.Text);
            redeemed = use.RedeemedCount;
            return CouponCustomerAccess.CheckAssignedUse(
                code,
                txtMobile?.Text,
                use.HasAssignments,
                use.PhoneIsAssigned,
                usesPerPhone,
                use.RedeemedCount,
                use.SpecialOnly,
                validTo);
        }

        private bool TryLoadCouponRecord(
            string code,
            out decimal minAmount,
            out decimal discountAmount,
            out decimal discountPercent,
            out string discountType,
            out DateTime validFrom,
            out DateTime validTo,
            out bool isActive,
            out int usesPerPhone,
            out bool found,
            out bool forSpecial)
        {
            minAmount = 0;
            discountAmount = 0;
            discountPercent = 0;
            discountType = "fixed";
            validFrom = DateTime.MinValue;
            validTo = DateTime.MinValue;
            isActive = false;
            usesPerPhone = 1;
            found = false;
            forSpecial = false;

            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureCouponSchema(conn);

            using var cmd = new MySqlCommand(@"
SELECT min_purchase_amount,
       discount_amount,
       discount_percent,
       discount_type,
       DATE_FORMAT(valid_from, '%Y-%m-%d') AS valid_from,
       DATE_FORMAT(valid_to, '%Y-%m-%d') AS valid_to,
       is_active,
       uses_per_phone,
       IFNULL(for_special, 0) AS for_special
FROM inv_coupons
WHERE UPPER(coupon_code)=@code
LIMIT 1", conn);
            cmd.Parameters.AddWithValue("@code", code);

            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                return true;

            minAmount = CouponCalculations.ToAmount(reader["min_purchase_amount"]);
            discountAmount = CouponCalculations.ToAmount(reader["discount_amount"]);
            discountPercent = CouponCalculations.ToAmount(reader["discount_percent"]);
            discountType = reader["discount_type"]?.ToString() ?? "fixed";
            validFrom = CouponCalculations.ToDate(reader["valid_from"]);
            validTo = CouponCalculations.ToDate(reader["valid_to"]);
            isActive = CouponCalculations.ToBool(reader["is_active"]);
            usesPerPhone = CouponCustomerAccess.AllowedUses((int)CouponCalculations.ToAmount(reader["uses_per_phone"]));
            forSpecial = CouponCalculations.ToBool(reader["for_special"]);
            found = true;
            return true;
        }

        private void EnsureOrderPaymentColumns(MySqlConnection conn)
        {
            EnsureColumnExists(conn, "inv_orders", "payment_method", "VARCHAR(40) NOT NULL DEFAULT 'Cash'");
            DB.EnsureOrderCouponColumns(conn);
        }

        private void EnsureColumnExists(MySqlConnection conn, string tableName, string columnName, string definition)
        {
            using (MySqlCommand checkCmd = new MySqlCommand($"SHOW COLUMNS FROM `{tableName}` LIKE @col", conn))
            {
                checkCmd.Parameters.AddWithValue("@col", columnName);
                object result = checkCmd.ExecuteScalar();
                if (result != null)
                    return;
            }

            using (MySqlCommand alterCmd = new MySqlCommand($"ALTER TABLE `{tableName}` ADD COLUMN `{columnName}` {definition}", conn))
            {
                alterCmd.ExecuteNonQuery();
            }
        }

        private bool IsValidMobile(string mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile) || mobile.Length != 10)
                return false;

            foreach (char ch in mobile)
            {
                if (!char.IsDigit(ch))
                    return false;
            }

            return true;
        }

        private void RecalculateRowAmounts()
        {
            foreach (DataGridViewRow row in dgvRight.Rows)
            {
                if (row.IsNewRow)
                    continue;

                if (!decimal.TryParse(row.Cells[3].Value?.ToString(), out decimal price) ||
                    !int.TryParse(row.Cells[4].Value?.ToString(), out int qty) ||
                    !decimal.TryParse(row.Cells["GSTPercent"].Value?.ToString(), out decimal gstPercent))
                {
                    continue;
                }

                // Qty 0 rows are removed in CellEndEdit; skip if any remain.
                if (qty <= 0)
                    continue;

                if (SpecialPercentOwnsLines())
                {
                    decimal couponPercent = CouponShownPercent();
                    if (IsManualDiscountRow(row))
                    {
                        KeepSaleDiscountFixed(row);
                    }
                    else
                    {
                        decimal rewardPart = ClampDiscount(RowRewardPercent(row));
                        row.Cells["Manual_Discount"].Value = 0m;
                        row.Cells["Reward_Discount"].Value = rewardPart;
                        row.Cells[1].Value = couponPercent;
                    }
                    ApplyLineAmountsToRow(row, price, gstPercent, GetCellDecimal(row, 1), qty);
                    continue;
                }

                if (IsManualDiscountRow(row))
                {
                    KeepSaleDiscountFixed(row);
                }
                else
                {
                    SetDiscountBreakdown(
                        row,
                        GetCellDecimal(row, "Auto_Discount"),
                        0,
                        rewardApplied ? rewardDiscountPercent : GetCellDecimal(row, "Reward_Discount"));
                }

                decimal discount = GetCellDecimal(row, 1);
                ApplyLineAmountsToRow(row, price, gstPercent, discount, qty);
            }

            RecalculateTotals();
        }
    }
}
