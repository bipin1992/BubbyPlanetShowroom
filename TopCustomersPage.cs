using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MySql.Data.MySqlClient;

namespace BubbyPlanetShowroom
{
    public class TopCustomersPage : UserControl
    {
        readonly ComboBox cmbRange = new ComboBox();
        readonly ComboBox cmbSort = new ComboBox();
        readonly TextBox txtFrom = new TextBox();
        readonly TextBox txtTo = new TextBox();
        readonly ComboBox cmbCoupon = new ComboBox();
        readonly ComboBox cmbFindCoupon = new ComboBox();
        bool bindingCoupons;
        readonly List<CouponChoice> loadedCoupons = new();
        DataTable? rankedCustomers;
        bool applyingRange;
        readonly CopyableGrid dgvTop = new CopyableGrid();
        readonly CopyableGrid dgvAssigned = new CopyableGrid();
        readonly Label lblStatus = new Label();
        readonly Label lblSmsStatus = new Label();
        readonly TextBox txtSentNumbers = new TextBox();
        readonly RadioButton rdoSendTest = new RadioButton();
        readonly RadioButton rdoSendCustomers = new RadioButton();
        readonly TextBox txtTestNumber = new TextBox();
        readonly ComboBox cmbTestCoupon = new ComboBox();
        readonly Label lblSendMode = new Label();
        Button btnSend = null!;
        bool reloadBusy;
        bool sendBusy;
        bool savingCouponCell;
        string couponCellBeforeEdit = "";

        public TopCustomersPage()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.White;
            Build();
            Load += (_, _) => Reload();
        }

        public void Reload()
        {
            if (reloadBusy)
                return;

            reloadBusy = true;
            try
            {
                LoadCouponChoices();
                LoadTopCustomers();
            }
            finally
            {
                reloadBusy = false;
            }
        }

        void Build()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                BackColor = Color.White
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 46F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 54F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));

            var title = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Padding = new Padding(12, 0, 0, 0),
                Text = "Top customers — filter a rank range, then assign or update a coupon"
            };

            var filterBar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 6) };
            cmbRange.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbRange.Width = 160;
            cmbRange.Dock = DockStyle.Left;
            cmbRange.Items.Add("All time");
            cmbRange.Items.Add("This month");
            cmbRange.SelectedIndex = 0;
            cmbRange.SelectedIndexChanged += (_, _) =>
            {
                if (!reloadBusy)
                    LoadTopCustomers();
            };
            cmbSort.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSort.Width = 170;
            cmbSort.Dock = DockStyle.Left;
            cmbSort.Items.Add("Highest purchase");
            cmbSort.Items.Add("Most bills");
            cmbSort.Items.Add("Latest purchase");
            cmbSort.SelectedIndex = 0;
            cmbSort.SelectedIndexChanged += (_, _) =>
            {
                if (!reloadBusy)
                    LoadTopCustomers();
            };
            var lblFrom = new Label
            {
                Text = "From",
                Dock = DockStyle.Left,
                Width = 52,
                TextAlign = ContentAlignment.MiddleLeft
            };
            txtFrom.Dock = DockStyle.Left;
            txtFrom.Width = 56;
            txtFrom.MaxLength = 4;
            txtFrom.Text = "1";
            txtFrom.KeyPress += TxtTop_KeyPress;
            txtFrom.Leave += (_, _) => ApplyRankRange();
            txtFrom.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter)
                    return;
                e.SuppressKeyPress = true;
                ApplyRankRange();
            };
            var lblTo = new Label
            {
                Text = "To",
                Dock = DockStyle.Left,
                Width = 28,
                TextAlign = ContentAlignment.MiddleLeft
            };
            txtTo.Dock = DockStyle.Left;
            txtTo.Width = 56;
            txtTo.MaxLength = 4;
            txtTo.Text = "10";
            txtTo.KeyPress += TxtTop_KeyPress;
            txtTo.Leave += (_, _) => ApplyRankRange();
            txtTo.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter)
                    return;
                e.SuppressKeyPress = true;
                ApplyRankRange();
            };
            var btnRefresh = new Button { Text = "Refresh", Width = 90, Dock = DockStyle.Left };
            btnRefresh.Click += (_, _) => Reload();
            filterBar.Controls.Add(btnRefresh);
            filterBar.Controls.Add(txtTo);
            filterBar.Controls.Add(lblTo);
            filterBar.Controls.Add(txtFrom);
            filterBar.Controls.Add(lblFrom);
            filterBar.Controls.Add(cmbSort);
            filterBar.Controls.Add(cmbRange);

            StyleGrid(dgvTop);
            dgvTop.Columns.Add(Col("rank", "Rank", 8));
            dgvTop.Columns.Add(Col("customer_name", "Customer", 28));
            dgvTop.Columns.Add(Col("phone", "Mobile", 16));
            dgvTop.Columns.Add(Col("bill_count", "Bills", 10));
            dgvTop.Columns.Add(MoneyCol("total_purchase", "Purchase ₹", 16));
            dgvTop.Columns.Add(DateCol("last_purchase", "Last purchase"));
            EnableGridCopy(dgvTop);

            var assignBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 2,
                Padding = new Padding(12, 6, 12, 6)
            };
            assignBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88F));
            assignBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            assignBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124F));
            assignBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120F));
            assignBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128F));
            assignBar.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            assignBar.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            cmbCoupon.Dock = DockStyle.Fill;
            cmbCoupon.DropDownStyle = ComboBoxStyle.DropDownList;
            var btnUpdate = new Button { Text = "Update these", Dock = DockStyle.Fill };
            var btnAssign = new Button { Text = "Assign these", Dock = DockStyle.Fill };
            var btnRemove = new Button { Text = "Remove these", Dock = DockStyle.Fill };
            btnUpdate.Click += (_, _) => UpdateRankGroup();
            btnAssign.Click += (_, _) => AssignRankGroup();
            btnRemove.Click += (_, _) => RemoveRankGroup();
            cmbFindCoupon.Dock = DockStyle.Fill;
            cmbFindCoupon.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFindCoupon.DropDownWidth = 360;
            cmbFindCoupon.SelectedIndexChanged += (_, _) =>
            {
                if (!reloadBusy && !bindingCoupons)
                    LoadAssignments();
            };
            var btnCopyNumbers = new Button { Text = "Copy numbers", Dock = DockStyle.Fill };
            btnCopyNumbers.Click += (_, _) => CopyAssignedNumbers();
            assignBar.Controls.Add(new Label { Text = "Coupon", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
            assignBar.Controls.Add(cmbCoupon, 1, 0);
            assignBar.Controls.Add(btnUpdate, 2, 0);
            assignBar.Controls.Add(btnAssign, 3, 0);
            assignBar.Controls.Add(btnRemove, 4, 0);
            assignBar.Controls.Add(new Label { Text = "Find", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
            assignBar.Controls.Add(cmbFindCoupon, 1, 1);
            assignBar.Controls.Add(btnCopyNumbers, 2, 1);
            assignBar.SetColumnSpan(btnCopyNumbers, 3);

            StyleGrid(dgvAssigned);
            dgvAssigned.Columns.Add(Col("rank", "Rank", 8));
            DataGridViewTextBoxColumn assignedId = Col("id", "ID", 8);
            assignedId.Visible = false;
            dgvAssigned.Columns.Add(assignedId);
            DataGridViewTextBoxColumn customerId = Col("customer_id", "CustomerId", 8);
            customerId.Visible = false;
            dgvAssigned.Columns.Add(customerId);
            dgvAssigned.Columns.Add(Col("customer_name", "Customer", 22));
            dgvAssigned.Columns.Add(Col("phone", "Mobile", 14));
            var couponColumn = new DataGridViewComboBoxColumn
            {
                Name = "coupon_code",
                DataPropertyName = "coupon_code",
                HeaderText = "Coupon",
                FillWeight = 24,
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                DisplayMember = "Label",
                ValueMember = "Code",
                DropDownWidth = 360
            };
            couponColumn.DefaultCellStyle.NullValue = "";
            dgvAssigned.Columns.Add(couponColumn);
            BindCouponColumn(null);
            dgvAssigned.Columns.Add(Col("uses_per_phone", "Allowed", 10));
            dgvAssigned.Columns.Add(Col("used_count", "Used", 10));
            dgvAssigned.Columns.Add(Col("uses_left", "Left", 10));
            dgvAssigned.ReadOnly = false;
            dgvAssigned.EditMode = DataGridViewEditMode.EditOnEnter;
            dgvAssigned.CellClick += DgvAssigned_CouponClick;
            foreach (DataGridViewColumn column in dgvAssigned.Columns)
                column.ReadOnly = column.Name != "coupon_code";
            dgvAssigned.CellBeginEdit += (_, e) =>
            {
                if (e.RowIndex < 0 || dgvAssigned.Columns[e.ColumnIndex].Name != "coupon_code")
                {
                    e.Cancel = true;
                    return;
                }

                couponCellBeforeEdit = CouponCodeFromCell(dgvAssigned.Rows[e.RowIndex].Cells["coupon_code"]?.Value);
            };
            dgvAssigned.CellEndEdit += DgvAssigned_CellEndEdit;
            dgvAssigned.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || dgvAssigned.Columns[e.ColumnIndex].Name != "coupon_code")
                    return;
                if (!string.IsNullOrWhiteSpace(e.Value?.ToString()))
                    return;
                e.CellStyle.ForeColor = Color.FromArgb(148, 163, 184);
            };
            EnableGridCopy(dgvAssigned);

            lblStatus.Dock = DockStyle.Fill;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.Padding = new Padding(12, 0, 8, 0);
            lblStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblStatus.Text = "Assign these adds the coupon only to customers in this filter who do not have one. Anyone already assigned stays on the list after ranks change.";

            var topHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 4) };
            topHost.Controls.Add(dgvTop);
            var assignedHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 0) };
            assignedHost.Controls.Add(dgvAssigned);

            root.Controls.Add(title, 0, 0);
            root.Controls.Add(filterBar, 0, 1);
            root.Controls.Add(topHost, 0, 2);
            root.Controls.Add(assignBar, 0, 3);
            root.Controls.Add(assignedHost, 0, 4);
            root.Controls.Add(lblStatus, 0, 5);

            var page = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.White
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320F));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            page.Controls.Add(root, 0, 0);
            page.Controls.Add(BuildSmsSection(), 1, 0);
            Controls.Add(page);
        }

        Panel BuildSmsSection()
        {
            var section = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(248, 250, 252),
                Padding = new Padding(14, 12, 14, 12)
            };
            section.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(226, 232, 240));
                e.Graphics.DrawLine(pen, 0, 0, 0, section.Height);
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            lblSendMode.Text = "Test message";
            lblSendMode.Dock = DockStyle.Fill;
            lblSendMode.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            lblSendMode.TextAlign = ContentAlignment.MiddleLeft;
            stack.Controls.Add(lblSendMode, 0, 0);

            var destination = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2
            };
            destination.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            destination.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            rdoSendTest.Text = "Test number";
            rdoSendTest.Dock = DockStyle.Fill;
            rdoSendTest.Margin = new Padding(0);
            rdoSendCustomers.Text = "Actual customers";
            rdoSendCustomers.Dock = DockStyle.Fill;
            rdoSendCustomers.Margin = new Padding(0);
            suppressTestingPublish = true;
            rdoSendTest.Checked = Testing.Enabled;
            rdoSendCustomers.Checked = !Testing.Enabled;
            rdoSendTest.CheckedChanged += (_, _) => PublishTesting();
            rdoSendCustomers.CheckedChanged += (_, _) => PublishTesting();
            destination.Controls.Add(rdoSendTest, 0, 0);
            destination.Controls.Add(rdoSendCustomers, 0, 1);
            rdoSendTest.Checked = Testing.Enabled;
            rdoSendCustomers.Checked = !Testing.Enabled;
            suppressTestingPublish = false;
            stack.Controls.Add(destination, 0, 1);

            var testRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1
            };
            testRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96F));
            testRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            txtTestNumber.Dock = DockStyle.Fill;
            txtTestNumber.MaxLength = 10;
            txtTestNumber.Font = new Font("Segoe UI", 10F);
            txtTestNumber.KeyPress += TxtTop_KeyPress;
            testRow.Controls.Add(new Label
            {
                Text = "Test number",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            testRow.Controls.Add(txtTestNumber, 1, 0);
            stack.Controls.Add(testRow, 0, 2);

            var couponRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1
            };
            couponRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96F));
            couponRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            cmbTestCoupon.Dock = DockStyle.Fill;
            cmbTestCoupon.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTestCoupon.Font = new Font("Segoe UI", 10F);
            cmbTestCoupon.DropDownWidth = 360;
            couponRow.Controls.Add(new Label
            {
                Text = "Coupon",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            couponRow.Controls.Add(cmbTestCoupon, 1, 0);
            stack.Controls.Add(couponRow, 0, 3);

            var actions = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1
            };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            btnSend = new Button
            {
                Text = "Send",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 4, 2),
                Enabled = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White,
                UseVisualStyleBackColor = false
            };
            btnSend.FlatAppearance.BorderSize = 0;
            var btnCopy = new Button { Text = "Copy", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 4, 2) };
            var btnReport = new Button { Text = "Report", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 0, 2) };
            btnSend.Click += (_, _) => SendCouponSms();
            btnCopy.Click += (_, _) => CopySentNumbers();
            btnReport.Click += (_, _) => ShowSendReport();
            actions.Controls.Add(btnSend, 0, 0);
            actions.Controls.Add(btnCopy, 1, 0);
            actions.Controls.Add(btnReport, 2, 0);
            stack.Controls.Add(actions, 0, 4);

            lblSmsStatus.Dock = DockStyle.Fill;
            lblSmsStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblSmsStatus.Text = "";
            stack.Controls.Add(lblSmsStatus, 0, 5);

            txtSentNumbers.Dock = DockStyle.Fill;
            txtSentNumbers.Multiline = true;
            txtSentNumbers.ReadOnly = true;
            txtSentNumbers.ScrollBars = ScrollBars.Vertical;
            txtSentNumbers.Font = new Font("Segoe UI", 10F);
            txtSentNumbers.BorderStyle = BorderStyle.FixedSingle;
            txtSentNumbers.BackColor = Color.White;
            stack.Controls.Add(txtSentNumbers, 0, 6);

            section.Controls.Add(stack);
            ApplyTestingUi(Testing.Enabled);
            return section;
        }

        void SendCouponSms()
        {
            if (sendBusy)
                return;

            sendBusy = true;
            btnSend.Enabled = false;
            try
            {
                lblSmsStatus.Text = "Checking...";
                lblSmsStatus.Refresh();
                txtSentNumbers.Clear();
                PublishTesting();
                if (Testing.Enabled)
                {
                    SendTestCouponMessage();
                    return;
                }

                if (!TryPhonesInRankRange(out List<string> filterPhones, out _, out _, out string band))
                {
                    lblSmsStatus.Text = "No mobiles in " + band + ".";
                    MessageBox.Show("This filter has no customers. Nothing was sent.", "Send", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var assigned = new Dictionary<string, Outbound>();
                using (var conn = DB.GetConnection())
                {
                    conn.Open();
                    DB.EnsureCouponSchema(conn);
                    using var numbers = new MySqlCommand(@"
SELECT p.phone,
       IFNULL(p.customer_id, 0) AS customer_id,
       c.coupon_code,
       IFNULL(c.offer_message, '') AS offer_message
FROM inv_coupon_phones p
INNER JOIN inv_coupons c ON c.id = p.coupon_id
ORDER BY p.phone", conn);
                    using var reader = numbers.ExecuteReader();
                    while (reader.Read())
                    {
                        string phone = CouponCustomerAccess.NormalizePhone(reader["phone"]?.ToString());
                        if (phone.Length != 10 || assigned.ContainsKey(phone))
                            continue;
                        int.TryParse(reader["customer_id"]?.ToString(), out int customerId);
                        assigned[phone] = new Outbound
                        {
                            Phone = phone,
                            CustomerId = customerId,
                            Coupon = CouponCalculations.NormalizeCode(reader["coupon_code"]?.ToString()),
                            Message = (reader["offer_message"]?.ToString() ?? "").Trim()
                        };
                    }
                }

                var ready = new List<Outbound>();
                int noCoupon = 0;
                int noMessage = 0;
                foreach (string phone in filterPhones)
                {
                    if (!assigned.TryGetValue(phone, out Outbound? item))
                    {
                        noCoupon++;
                        continue;
                    }

                    if (item.Message.Length == 0)
                    {
                        noMessage++;
                        continue;
                    }

                    ready.Add(item);
                }

                if (ready.Count == 0)
                {
                    lblSmsStatus.Text = "No coupon message in " + band + ".";
                    MessageBox.Show("Assign a coupon with a message to this filter first. Nothing was sent.", "Send", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var queue = ready;
                var confirmNumbers = new List<string>();
                foreach (Outbound item in ready)
                    confirmNumbers.Add(item.Phone);

                string heading = "This message will go to these " + confirmNumbers.Count + " customer numbers.";
                using (var confirm = new SendNumbersConfirmForm(heading, confirmNumbers))
                {
                    Form? owner = FindForm();
                    DialogResult answer = owner == null ? confirm.ShowDialog() : confirm.ShowDialog(owner);
                    if (answer != DialogResult.OK)
                    {
                        lblSmsStatus.Text = "Send cancelled.";
                        ShowFilterNumbers(confirmNumbers, false);
                        return;
                    }
                }

                var sent = new List<FailedMobile>();
                var whatsAppPhones = new List<string>();
                ShowFilterNumbers(confirmNumbers, false);
                foreach (Outbound item in queue)
                {
                    lblSmsStatus.Text = "WhatsApp " + item.Phone + "...";
                    lblSmsStatus.Refresh();
                    string? reason = WhatsAppFailure(item.Phone, item.Message);
                    bool went = reason == null;
                    string result = went ? "WhatsApp sent" : (reason ?? "Did not send");
                    sent.Add(new FailedMobile
                    {
                        Phone = item.Phone,
                        CustomerId = item.CustomerId,
                        Coupon = item.Coupon,
                        Reason = result,
                        Sms = "SMS not sent"
                    });
                    if (went)
                        whatsAppPhones.Add(item.Phone);
                }
                ShowFilterNumbers(confirmNumbers, true);

                string summary = whatsAppPhones.Count + " on WhatsApp, of " + ready.Count + " in " + band + ".";
                if (noCoupon > 0)
                    summary += " " + noCoupon + " had no coupon.";
                if (noMessage > 0)
                    summary += " " + noMessage + " had no message.";
                if (confirmNumbers.Count > 0)
                    summary += " Numbers are copied.";
                try
                {
                    SaveSendLog(sent);
                    int askedFrom = int.TryParse(txtFrom.Text.Trim(), out int typedFrom) ? typedFrom : 1;
                    int askedTo = int.TryParse(txtTo.Text.Trim(), out int typedTo) ? typedTo : askedFrom;
                    string sentMessage = "";
                    foreach (Outbound item in ready)
                    {
                        if (sentMessage.Length == 0)
                            sentMessage = item.Message;
                        else if (sentMessage != item.Message
                            && sentMessage.IndexOf(item.Message, StringComparison.Ordinal) < 0)
                            sentMessage += Environment.NewLine + Environment.NewLine + item.Message;
                    }
                    var reportPhones = new List<string>();
                    var whatsAppResult = new Dictionary<string, string>();
                    reportPhones.AddRange(filterPhones);
                    foreach (string phone in filterPhones)
                        whatsAppResult[phone] = "Not sent";
                    foreach (FailedMobile item in sent)
                        whatsAppResult[item.Phone] = item.Reason;
                    SaveFilterReport(band, askedFrom, askedTo, reportPhones, whatsAppResult, sentMessage);
                    summary += " Report saved for " + band + ".";
                }
                catch (Exception ex)
                {
                    summary += " Report not saved: " + ex.Message;
                }

                lblSmsStatus.Text = summary;
            }
            finally
            {
                sendBusy = false;
                btnSend.Enabled = true;
            }
        }

        bool suppressTestingPublish;

        void PublishTesting()
        {
            if (suppressTestingPublish)
                return;

            Testing.Enabled = rdoSendTest.Checked;
            ApplyTestingUi(Testing.Enabled);
        }

        void ApplyTestingUi(bool testing)
        {
            txtTestNumber.Enabled = testing;
            cmbTestCoupon.Enabled = testing;
            lblSendMode.Text = testing ? "Test message" : "This filter";
            if (btnSend != null)
                btnSend.Text = testing ? "Test" : "Send";
        }

        void SendTestCouponMessage()
        {
            string testPhone = CouponCustomerAccess.NormalizePhone(txtTestNumber.Text);
            if (!IsTenDigitMobile(testPhone))
            {
                lblSmsStatus.Text = "Enter a 10-digit test number.";
                MessageBox.Show("Enter a 10-digit test number.", "Test", MessageBoxButtons.OK, MessageBoxIcon.Information);
                txtTestNumber.Focus();
                return;
            }

            if (cmbTestCoupon.SelectedItem is not CouponChoice coupon || coupon.Id <= 0)
            {
                lblSmsStatus.Text = "Select a coupon.";
                MessageBox.Show("Select a coupon code.", "Test", MessageBoxButtons.OK, MessageBoxIcon.Information);
                cmbTestCoupon.Focus();
                return;
            }

            string message = (coupon.Message ?? "").Trim();
            if (message.Length == 0)
            {
                lblSmsStatus.Text = coupon.Code + " has no message.";
                MessageBox.Show("This coupon has no message. Nothing was sent.", "Test", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var confirmNumbers = new List<string> { testPhone };
            string heading = "Coupon " + coupon.Code + " will go only to this test number.";
            using (var confirm = new SendNumbersConfirmForm(heading, confirmNumbers))
            {
                Form? owner = FindForm();
                DialogResult answer = owner == null ? confirm.ShowDialog() : confirm.ShowDialog(owner);
                if (answer != DialogResult.OK)
                {
                    lblSmsStatus.Text = "Test cancelled.";
                    ShowFilterNumbers(confirmNumbers, false);
                    return;
                }
            }

            lblSmsStatus.Text = "WhatsApp " + testPhone + "...";
            lblSmsStatus.Refresh();
            string? reason = WhatsAppFailure(testPhone, message);
            bool went = reason == null;
            string result = went ? "WhatsApp sent" : (reason ?? "Did not send");
            var sent = new List<FailedMobile>
            {
                new FailedMobile
                {
                    Phone = testPhone,
                    CustomerId = 0,
                    Coupon = CouponCalculations.NormalizeCode(coupon.Code),
                    Reason = result,
                    Sms = "SMS not sent"
                }
            };
            ShowFilterNumbers(confirmNumbers, true);

            string summary = went
                ? "Test sent to " + testPhone + " for " + coupon.Code + "."
                : "Test to " + testPhone + " did not send. " + result;
            try
            {
                SaveSendLog(sent);
                var whatsAppResult = new Dictionary<string, string> { [testPhone] = result };
                SaveFilterReport("Test " + coupon.Code, 0, 0, confirmNumbers, whatsAppResult, message);
                summary += " Report saved.";
            }
            catch (Exception ex)
            {
                summary += " Report not saved: " + ex.Message;
            }

            lblSmsStatus.Text = summary;
        }

        void ShowFilterNumbers(List<string> phones, bool copy)
        {
            txtSentNumbers.Text = string.Join(Environment.NewLine, phones);
            if (!copy || phones.Count == 0)
                return;

            txtSentNumbers.SelectAll();
            try
            {
                Clipboard.SetText(txtSentNumbers.Text);
            }
            catch
            {
            }
        }

        void ShowLastSendForFilter()
        {
            if (sendBusy)
                return;
            if (!TryPhonesInRankRange(out List<string> phones, out _, out _, out _))
            {
                txtSentNumbers.Clear();
                return;
            }

            ShowFilterNumbers(phones, false);
        }

        void CopySentNumbers()
        {
            string numbers = (txtSentNumbers.Text ?? "").Trim();
            if (numbers.Length == 0)
            {
                lblSmsStatus.Text = "No numbers to copy.";
                return;
            }

            try
            {
                Clipboard.SetText(numbers);
                lblSmsStatus.Text = "Numbers copied. Paste them into SMS.";
            }
            catch (Exception ex)
            {
                lblSmsStatus.Text = "Could not copy. " + ex.Message;
            }
        }

        void SaveSendLog(List<FailedMobile> sent)
        {
            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureCouponSchema(conn);
            foreach (FailedMobile item in sent)
            {
                using var cmd = new MySqlCommand(@"
INSERT INTO inv_coupon_sends (phone, customer_id, coupon_code, whatsapp_status, sms_status)
VALUES (@phone, @customerId, @coupon, @whatsapp, @sms)", conn);
                cmd.Parameters.AddWithValue("@phone", item.Phone);
                cmd.Parameters.AddWithValue("@customerId", item.CustomerId > 0 ? item.CustomerId : DBNull.Value);
                cmd.Parameters.AddWithValue("@coupon", item.Coupon);
                cmd.Parameters.AddWithValue("@whatsapp", item.Reason);
                cmd.Parameters.AddWithValue("@sms", item.Sms.Length > 0 ? item.Sms : "SMS not sent");
                cmd.ExecuteNonQuery();
            }
        }

        static string FormatFilterReport(List<string> phones, Dictionary<string, string> whatsAppResult, string message)
        {
            var text = new StringBuilder();
            foreach (string phone in phones)
            {
                string result = whatsAppResult.TryGetValue(phone, out string? status) && status.Length > 0
                    ? status
                    : "Not sent";
                text.AppendLine(phone + "    " + result);
            }
            text.AppendLine();
            text.AppendLine("Message:");
            text.Append(message);
            return text.ToString();
        }

        void SaveFilterReport(string band, int rankFrom, int rankTo, List<string> phones, Dictionary<string, string> whatsAppResult, string message)
        {
            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureCouponSchema(conn);
            using var cmd = new MySqlCommand(@"
INSERT INTO inv_coupon_filter_reports (filter_label, rank_from, rank_to, report_text)
VALUES (@label, @fromRank, @toRank, @report)", conn);
            cmd.Parameters.AddWithValue("@label", band);
            cmd.Parameters.AddWithValue("@fromRank", rankFrom);
            cmd.Parameters.AddWithValue("@toRank", rankTo);
            cmd.Parameters.AddWithValue("@report", FormatFilterReport(phones, whatsAppResult, message));
            cmd.ExecuteNonQuery();
        }

        void ShowSendReport()
        {
            try
            {
                var saved = new List<SavedFilterReport>();
                using (var conn = DB.GetConnection())
                {
                    conn.Open();
                    DB.EnsureCouponSchema(conn);
                    using var cmd = new MySqlCommand(@"
SELECT id, filter_label, report_text, sent_at
FROM inv_coupon_filter_reports
ORDER BY sent_at DESC, id DESC", conn);
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        saved.Add(new SavedFilterReport
                        {
                            Id = Convert.ToInt32(reader["id"]),
                            Label = reader["filter_label"]?.ToString() ?? "",
                            Text = reader["report_text"]?.ToString() ?? "",
                            SentAt = reader["sent_at"] == DBNull.Value
                                ? DateTime.MinValue
                                : Convert.ToDateTime(reader["sent_at"])
                        });
                    }
                }

                if (saved.Count == 0)
                {
                    MessageBox.Show("No saved report yet. Send a filter first.", "Report", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                using var report = new CouponSendReportForm(saved);
                report.ShowDialog(FindForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open the report.\n" + ex.Message);
            }
        }

        internal sealed class SavedFilterReport
        {
            public int Id;
            public string Label = "";
            public string Text = "";
            public DateTime SentAt;

            public override string ToString()
            {
                string when = SentAt == DateTime.MinValue ? "" : SentAt.ToString("dd-MMM-yyyy HH:mm");
                return Label + "    " + when;
            }
        }

        sealed class FailedMobile
        {
            public string Phone = "";
            public int CustomerId;
            public string Coupon = "";
            public string Reason = "";
            public string Sms = "";
        }

        sealed class Outbound
        {
            public string Phone = "";
            public int CustomerId;
            public string Coupon = "";
            public string Message = "";
        }

        static bool IsTenDigitMobile(string? mobile)
        {
            if (string.IsNullOrEmpty(mobile) || mobile.Length != 10)
                return false;
            foreach (char ch in mobile)
            {
                if (!char.IsDigit(ch))
                    return false;
            }
            return true;
        }

        static bool IsWhatsAppMobile(string mobile)
        {
            return IsTenDigitMobile(mobile) && mobile[0] >= '6';
        }

        static string? WhatsAppFailure(string mobile, string message)
        {
            if (!IsTenDigitMobile(mobile))
                return "Not a mobile";
            if (!IsWhatsAppMobile(mobile))
                return "No WhatsApp";

            string body = (message ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            string text = Uri.EscapeDataString(body);
            if (!OpenLink("whatsapp://send?phone=91" + mobile + "&text=" + text))
                return "Did not open";

            if (!WaitUntilWhatsAppIsFront(8000))
                return "Did not send";

            Thread.Sleep(1500);
            if (!FocusWhatsApp())
                return "Did not send";

            try
            {
                Clipboard.SetText(body.Replace("\n", "\r\n"));
                SendKeys.SendWait("^a");
                Thread.Sleep(150);
                SendKeys.SendWait("^v");
                Thread.Sleep(250);
            }
            catch
            {
            }

            SendKeys.SendWait("{ENTER}");
            Thread.Sleep(900);
            return null;
        }

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        static extern uint GetCurrentThreadId();

        static bool WaitUntilWhatsAppIsFront(int milliseconds)
        {
            int until = Environment.TickCount + milliseconds;
            while (unchecked(until - Environment.TickCount) > 0)
            {
                if (FocusWhatsApp())
                    return true;
                Thread.Sleep(300);
            }

            return FocusWhatsApp();
        }

        static bool FocusWhatsApp()
        {
            foreach (string name in new[] { "WhatsApp.Root", "WhatsApp" })
            {
                if (FocusProcess(name))
                    return true;
            }

            foreach (Process process in Process.GetProcesses())
            {
                if (process.MainWindowHandle == IntPtr.Zero)
                    continue;
                string title = process.MainWindowTitle ?? "";
                if (title.IndexOf("WhatsApp", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (ForceForeground(process.MainWindowHandle))
                    return true;
            }

            return false;
        }

        static bool FocusProcess(string name)
        {
            foreach (Process process in Process.GetProcessesByName(name))
            {
                if (process.MainWindowHandle == IntPtr.Zero)
                    continue;
                if (ForceForeground(process.MainWindowHandle))
                    return true;
            }

            return false;
        }

        static bool ForceForeground(IntPtr window)
        {
            if (window == IntPtr.Zero)
                return false;

            ShowWindow(window, IsIconic(window) ? 9 : 5);

            IntPtr foreground = GetForegroundWindow();
            uint thisThread = GetCurrentThreadId();
            uint foregroundThread = GetWindowThreadProcessId(foreground, out _);
            uint targetThread = GetWindowThreadProcessId(window, out _);
            if (foregroundThread != 0 && foregroundThread != thisThread)
                AttachThreadInput(foregroundThread, thisThread, true);
            if (targetThread != 0 && targetThread != thisThread)
                AttachThreadInput(targetThread, thisThread, true);

            BringWindowToTop(window);
            SetForegroundWindow(window);

            if (foregroundThread != 0 && foregroundThread != thisThread)
                AttachThreadInput(foregroundThread, thisThread, false);
            if (targetThread != 0 && targetThread != thisThread)
                AttachThreadInput(targetThread, thisThread, false);

            Thread.Sleep(200);
            return GetForegroundWindow() == window;
        }

        static bool OpenLink(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        void LoadTopCustomers()
        {
            try
            {
                bool thisMonth = cmbRange.SelectedIndex == 1;
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);
                DB.EnsureOrderCouponColumns(conn);

                string sql = @"
SELECT
    c.id,
    TRIM(c.phone) AS phone,
    TRIM(CONCAT(IFNULL(c.first_name, ''), ' ', IFNULL(c.sur_name, ''))) AS customer_name,
    COUNT(DISTINCT o.id) AS bill_count,
    ROUND(IFNULL(SUM(" + CouponCalculations.SqlOrderBilledSale + @"), 0), 2) AS total_purchase,
    MAX(o.date_added) AS last_purchase
FROM inv_customers c
LEFT JOIN inv_orders o ON o.customer_id = c.id";

                if (thisMonth)
                    sql += " AND o.date_added >= @from AND o.date_added < @to";

                sql += @"
WHERE TRIM(IFNULL(c.phone, '')) REGEXP '^[0-9]{10}$'
GROUP BY c.id, c.phone, c.first_name, c.sur_name
ORDER BY " + SortSql() + ", c.id LIMIT " + CouponCustomerAccess.MaxTopList;

                using var cmd = new MySqlCommand(sql, conn);
                if (thisMonth)
                {
                    (DateTime from, DateTime toExclusive) = CouponCustomerAccess.ThisMonth(DateTime.Today);
                    cmd.Parameters.Add("@from", MySqlDbType.DateTime).Value = from;
                    cmd.Parameters.Add("@to", MySqlDbType.DateTime).Value = toExclusive;
                }

                var table = new DataTable();
                using (var adapter = new MySqlDataAdapter(cmd))
                    adapter.Fill(table);

                if (!table.Columns.Contains("rank"))
                {
                    DataColumn rank = table.Columns.Add("rank", typeof(int));
                    rank.SetOrdinal(0);
                }

                for (int i = 0; i < table.Rows.Count; i++)
                    table.Rows[i]["rank"] = i + 1;

                rankedCustomers = table;
                ShowRankRange(thisMonth);
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Could not load top customers.";
                MessageBox.Show("Failed to load top customers.\n" + ex.Message);
            }
        }

        void LoadCouponChoices()
        {
            int previousId = (cmbCoupon.SelectedItem as CouponChoice)?.Id ?? 0;
            int previousTestId = (cmbTestCoupon.SelectedItem as CouponChoice)?.Id ?? 0;
            int previousFindId = (cmbFindCoupon.SelectedItem as CouponChoice)?.Id ?? 0;
            bindingCoupons = true;
            loadedCoupons.Clear();
            cmbCoupon.Items.Clear();
            cmbTestCoupon.Items.Clear();
            cmbFindCoupon.Items.Clear();
            cmbCoupon.Items.Add(new CouponChoice { Id = 0, Code = "Select" });
            cmbTestCoupon.Items.Add(new CouponChoice { Id = 0, Code = "Select" });
            cmbFindCoupon.Items.Add(new CouponChoice { Id = 0, Code = "All numbers" });
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);
                using var cmd = new MySqlCommand(@"
SELECT id, coupon_code, title, uses_per_phone, IFNULL(offer_message, '') AS offer_message
FROM inv_coupons
ORDER BY is_active DESC, coupon_code", conn);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var choice = new CouponChoice
                    {
                        Id = Convert.ToInt32(reader["id"]),
                        Code = reader["coupon_code"]?.ToString() ?? "",
                        Title = reader["title"]?.ToString() ?? "",
                        UsesPerPhone = Convert.ToInt32(reader["uses_per_phone"]),
                        Message = (reader["offer_message"]?.ToString() ?? "").Trim()
                    };
                    loadedCoupons.Add(choice);
                    cmbCoupon.Items.Add(choice);
                    cmbTestCoupon.Items.Add(choice);
                    cmbFindCoupon.Items.Add(choice);
                    if (previousId > 0 && choice.Id == previousId)
                        cmbCoupon.SelectedItem = choice;
                    if (previousTestId > 0 && choice.Id == previousTestId)
                        cmbTestCoupon.SelectedItem = choice;
                    if (previousFindId > 0 && choice.Id == previousFindId)
                        cmbFindCoupon.SelectedItem = choice;
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Could not load coupons.";
                MessageBox.Show("Failed to load coupons.\n" + ex.Message);
            }
            finally
            {
                bindingCoupons = false;
            }

            if (cmbCoupon.SelectedIndex < 0)
                cmbCoupon.SelectedIndex = 0;
            if (cmbTestCoupon.SelectedIndex < 0)
                cmbTestCoupon.SelectedIndex = 0;
            if (cmbFindCoupon.SelectedIndex < 0)
                cmbFindCoupon.SelectedIndex = 0;
        }

        string SelectedFindCouponCode()
        {
            if (cmbFindCoupon.SelectedItem is not CouponChoice choice || choice.Id <= 0)
                return "";
            return CouponCalculations.NormalizeCode(choice.Code);
        }

        void CopyAssignedNumbers()
        {
            string wanted = SelectedFindCouponCode();
            var phones = new List<string>();
            foreach (DataGridViewRow row in dgvAssigned.Rows)
            {
                if (row.IsNewRow)
                    continue;
                string phone = CouponCustomerAccess.NormalizePhone(row.Cells["phone"]?.Value?.ToString());
                string code = CouponCodeFromCell(row.Cells["coupon_code"]?.Value);
                if (phone.Length != 10 || code.Length == 0)
                    continue;
                if (wanted.Length > 0 && code != wanted)
                    continue;
                if (!phones.Contains(phone))
                    phones.Add(phone);
            }

            if (phones.Count == 0)
            {
                string which = wanted.Length == 0 ? "a coupon" : wanted;
                MessageBox.Show("No numbers are assigned to " + which + ".");
                return;
            }

            try
            {
                Clipboard.SetText(string.Join(Environment.NewLine, phones));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not copy numbers.\n" + ex.Message);
                return;
            }

            string label = wanted.Length == 0 ? "Assigned coupons" : wanted;
            lblStatus.Text = "Copied " + phones.Count + " numbers for " + label + ".";
        }

        void EnableGridCopy(CopyableGrid grid)
        {
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
            grid.MultiSelect = true;
            grid.TryCopy = () => CopyGridSelection(grid);

            var copyItem = new ToolStripMenuItem("Copy");
            copyItem.ShortcutKeyDisplayString = "Ctrl+C";
            copyItem.Click += (_, _) => CopyGridSelection(grid);
            var menu = new ContextMenuStrip();
            menu.Items.Add(copyItem);
            menu.Opening += (_, e) =>
            {
                Point point = grid.PointToClient(Cursor.Position);
                DataGridView.HitTestInfo hit = grid.HitTest(point.X, point.Y);
                if (hit.RowIndex < 0 || hit.ColumnIndex < 0)
                {
                    e.Cancel = true;
                    return;
                }

                DataGridViewCell cell = grid.Rows[hit.RowIndex].Cells[hit.ColumnIndex];
                if (!cell.Selected)
                {
                    grid.ClearSelection();
                    cell.Selected = true;
                    if (grid.Columns[hit.ColumnIndex].Name != "coupon_code")
                        grid.CurrentCell = cell;
                }

                string column = grid.Columns[hit.ColumnIndex].Name;
                copyItem.Text = column == "phone" ? "Copy number"
                    : column == "customer_name" ? "Copy name"
                    : "Copy";
            };
            grid.ContextMenuStrip = menu;
            grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0)
                    return;
                string column = grid.Columns[e.ColumnIndex].Name;
                if (column != "customer_name" && column != "phone")
                    return;

                grid.ClearSelection();
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
                grid.CurrentCell.Selected = true;
                CopyGridSelection(grid);
            };
        }

        bool CopyGridSelection(DataGridView grid)
        {
            var cells = new List<DataGridViewCell>();
            foreach (DataGridViewCell cell in grid.SelectedCells)
            {
                if (cell.RowIndex < 0 || cell.OwningRow == null || cell.OwningRow.IsNewRow)
                    continue;
                cells.Add(cell);
            }

            if (cells.Count == 0
                && grid.CurrentCell is DataGridViewCell current
                && current.RowIndex >= 0
                && current.OwningRow is { IsNewRow: false })
                cells.Add(current);
            if (cells.Count == 0)
                return false;

            cells.Sort((a, b) =>
            {
                int byRow = a.RowIndex.CompareTo(b.RowIndex);
                return byRow != 0 ? byRow : a.ColumnIndex.CompareTo(b.ColumnIndex);
            });

            var columnIndexes = new List<int>();
            foreach (DataGridViewCell cell in cells)
            {
                if (!columnIndexes.Contains(cell.ColumnIndex))
                    columnIndexes.Add(cell.ColumnIndex);
            }

            string text;
            if (columnIndexes.Count == 1)
            {
                var lines = new List<string>();
                foreach (DataGridViewCell cell in cells)
                {
                    string value = CellCopyText(cell);
                    if (value.Length > 0)
                        lines.Add(value);
                }

                text = string.Join(Environment.NewLine, lines);
            }
            else
            {
                var lines = new List<string>();
                int lastRow = int.MinValue;
                var rowParts = new List<string>();
                foreach (DataGridViewCell cell in cells)
                {
                    if (cell.RowIndex != lastRow)
                    {
                        if (rowParts.Count > 0)
                            lines.Add(string.Join("\t", rowParts));
                        rowParts.Clear();
                        lastRow = cell.RowIndex;
                    }

                    rowParts.Add(CellCopyText(cell));
                }

                if (rowParts.Count > 0)
                    lines.Add(string.Join("\t", rowParts));
                text = string.Join(Environment.NewLine, lines);
            }

            if (text.Length == 0)
                return false;

            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not copy.\n" + ex.Message);
                return true;
            }

            bool onlyNames = true;
            bool onlyPhones = true;
            foreach (DataGridViewCell cell in cells)
            {
                string name = cell.OwningColumn?.Name ?? "";
                if (name != "customer_name")
                    onlyNames = false;
                if (name != "phone")
                    onlyPhones = false;
            }

            string what = onlyNames
                ? (cells.Count == 1 ? "name" : cells.Count + " names")
                : onlyPhones
                    ? (cells.Count == 1 ? "number" : cells.Count + " numbers")
                    : (cells.Count == 1 ? "cell" : cells.Count + " cells");
            lblStatus.Text = "Copied " + what + ".";
            return true;
        }

        static string CellCopyText(DataGridViewCell cell)
        {
            object? value = cell.FormattedValue ?? cell.Value;
            return (value?.ToString() ?? "").Trim();
        }

        void LoadAssignments()
        {
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);

                using var cmd = new MySqlCommand(@"
SELECT
    p.id,
    p.phone,
    IFNULL(p.customer_id, 0) AS customer_id,
    IFNULL(names.customer_name, '') AS customer_name,
    c.coupon_code,
    c.uses_per_phone,
    IFNULL(used.used_count, 0) AS used_count
FROM inv_coupon_phones p
INNER JOIN inv_coupons c ON c.id = p.coupon_id
LEFT JOIN (
    SELECT
        TRIM(phone) AS phone,
        MAX(TRIM(CONCAT(IFNULL(first_name, ''), ' ', IFNULL(sur_name, '')))) AS customer_name
    FROM inv_customers
    GROUP BY TRIM(phone)
) names ON names.phone = p.phone
LEFT JOIN (
    SELECT
        TRIM(cu.phone) AS phone,
        UPPER(TRIM(o.coupon_code)) AS coupon_code,
        COUNT(*) AS used_count
    FROM inv_orders o
    INNER JOIN inv_customers cu ON cu.id = o.customer_id
    WHERE " + CouponCustomerAccess.SqlOrderStillHasItems + @"
    GROUP BY TRIM(cu.phone), UPPER(TRIM(o.coupon_code))
) used ON used.phone = p.phone AND used.coupon_code = UPPER(TRIM(c.coupon_code))
ORDER BY c.coupon_code, p.phone", conn);

                var table = new DataTable();
                using (var adapter = new MySqlDataAdapter(cmd))
                    adapter.Fill(table);

                var held = new Dictionary<int, (int id, string code, int uses, int used)>();
                var heldByPhone = new Dictionary<string, (int id, string code, int uses, int used)>();
                foreach (DataRow row in table.Rows)
                {
                    int uses = CouponCustomerAccess.AllowedUses(Convert.ToInt32(row["uses_per_phone"]));
                    int used = Convert.ToInt32(row["used_count"]);
                    (int id, string code, int uses, int used) assignment = (
                        Convert.ToInt32(row["id"]),
                        CouponCalculations.NormalizeCode(row["coupon_code"]?.ToString()),
                        uses,
                        used);
                    string ownerPhone = CouponCustomerAccess.NormalizePhone(row["phone"]?.ToString());
                    if (ownerPhone.Length == 10 && !heldByPhone.ContainsKey(ownerPhone))
                        heldByPhone[ownerPhone] = assignment;
                    if (!int.TryParse(row["customer_id"]?.ToString(), out int ownerId) || ownerId <= 0)
                        continue;
                    if (!held.ContainsKey(ownerId))
                        held[ownerId] = assignment;
                }

                DataTable grid = new DataTable();
                grid.Columns.Add("keep_order", typeof(int));
                grid.Columns.Add("sort_rank", typeof(int));
                grid.Columns.Add("rank", typeof(int));
                grid.Columns.Add("id", typeof(int));
                grid.Columns.Add("customer_id", typeof(int));
                grid.Columns.Add("phone", typeof(string));
                grid.Columns.Add("customer_name", typeof(string));
                grid.Columns.Add("coupon_code", typeof(string));
                grid.Columns.Add("uses_per_phone", typeof(int));
                grid.Columns.Add("used_count", typeof(int));
                grid.Columns.Add("uses_left", typeof(int));

                int askedFrom = int.TryParse(txtFrom.Text.Trim(), out int typedFrom) ? typedFrom : 1;
                int askedTo = int.TryParse(txtTo.Text.Trim(), out int typedTo) ? typedTo : askedFrom;
                DataTable ranked = rankedCustomers ?? new DataTable();
                (bool found, int fromRank, int toRank) = CouponCustomerAccess.ClipRankRange(
                    askedFrom, askedTo, ranked.Rows.Count);
                var seenPhones = new HashSet<string>();
                var seenCustomers = new HashSet<int>();
                var rankByCustomer = new Dictionary<int, int>();
                var rankByPhone = new Dictionary<string, int>();
                var nameByCustomer = new Dictionary<int, string>();
                var nameByPhone = new Dictionary<string, string>();
                foreach (DataRow customer in ranked.Rows)
                {
                    int.TryParse(customer["id"]?.ToString(), out int id);
                    int.TryParse(customer["rank"]?.ToString(), out int liveRank);
                    string livePhone = CouponCustomerAccess.NormalizePhone(customer["phone"]?.ToString());
                    string liveName = customer.Table.Columns.Contains("customer_name")
                        ? (customer["customer_name"]?.ToString() ?? "").Trim()
                        : "";
                    if (id > 0)
                    {
                        rankByCustomer[id] = liveRank;
                        nameByCustomer[id] = liveName;
                    }
                    if (livePhone.Length == 10 && !rankByPhone.ContainsKey(livePhone))
                    {
                        rankByPhone[livePhone] = liveRank;
                        nameByPhone[livePhone] = liveName;
                    }
                }

                if (found)
                {
                    foreach (DataRow customer in ranked.Rows)
                    {
                        if (!int.TryParse(customer["rank"]?.ToString(), out int rank))
                            continue;
                        if (!CouponCustomerAccess.RankInBand(rank, fromRank, toRank))
                            continue;
                        string phone = CouponCustomerAccess.NormalizePhone(customer["phone"]?.ToString());
                        if (phone.Length != 10 || !seenPhones.Add(phone))
                            continue;
                        int.TryParse(customer["id"]?.ToString(), out int customerId);
                        if (customerId > 0)
                            seenCustomers.Add(customerId);

                        DataRow line = grid.NewRow();
                        line["keep_order"] = 0;
                        line["sort_rank"] = rank;
                        line["rank"] = rank;
                        line["customer_id"] = customerId;
                        line["phone"] = phone;
                        line["customer_name"] = customer.Table.Columns.Contains("customer_name")
                            ? (customer["customer_name"]?.ToString() ?? "").Trim()
                            : "";
                        (int id, string code, int uses, int used) assignment = default;
                        bool hasCoupon = customerId > 0 && held.TryGetValue(customerId, out assignment);
                        if (!hasCoupon)
                            hasCoupon = heldByPhone.TryGetValue(phone, out assignment);
                        if (hasCoupon)
                        {
                            line["id"] = assignment.id;
                            line["coupon_code"] = assignment.code;
                            line["uses_per_phone"] = assignment.uses;
                            line["used_count"] = assignment.used;
                            line["uses_left"] = CouponCustomerAccess.UsesLeft(assignment.uses, assignment.used);
                        }
                        else
                        {
                            line["id"] = 0;
                            line["coupon_code"] = "";
                            line["uses_per_phone"] = DBNull.Value;
                            line["used_count"] = DBNull.Value;
                            line["uses_left"] = DBNull.Value;
                        }

                        grid.Rows.Add(line);
                    }
                }

                foreach (DataRow saved in table.Rows)
                {
                    string phone = CouponCustomerAccess.NormalizePhone(saved["phone"]?.ToString());
                    if (phone.Length != 10 || seenPhones.Contains(phone))
                        continue;
                    int.TryParse(saved["customer_id"]?.ToString(), out int customerId);
                    if (customerId > 0 && seenCustomers.Contains(customerId))
                        continue;
                    seenPhones.Add(phone);
                    if (customerId > 0)
                        seenCustomers.Add(customerId);

                    int liveRank = 0;
                    if (customerId > 0 && rankByCustomer.TryGetValue(customerId, out int byId))
                        liveRank = byId;
                    else if (rankByPhone.TryGetValue(phone, out int byPhone))
                        liveRank = byPhone;

                    string name = (saved["customer_name"]?.ToString() ?? "").Trim();
                    if (name.Length == 0 && customerId > 0 && nameByCustomer.TryGetValue(customerId, out string? named))
                        name = named;
                    if (name.Length == 0 && nameByPhone.TryGetValue(phone, out string? namedByPhone))
                        name = namedByPhone;

                    int uses = CouponCustomerAccess.AllowedUses(Convert.ToInt32(saved["uses_per_phone"]));
                    int used = Convert.ToInt32(saved["used_count"]);
                    DataRow line = grid.NewRow();
                    line["keep_order"] = 1;
                    line["sort_rank"] = liveRank > 0 ? liveRank : int.MaxValue;
                    line["rank"] = liveRank > 0 ? liveRank : DBNull.Value;
                    line["id"] = Convert.ToInt32(saved["id"]);
                    line["customer_id"] = customerId;
                    line["phone"] = phone;
                    line["customer_name"] = name;
                    line["coupon_code"] = CouponCalculations.NormalizeCode(saved["coupon_code"]?.ToString());
                    line["uses_per_phone"] = uses;
                    line["used_count"] = used;
                    line["uses_left"] = CouponCustomerAccess.UsesLeft(uses, used);
                    grid.Rows.Add(line);
                }

                string wanted = SelectedFindCouponCode();
                if (wanted.Length > 0)
                {
                    for (int i = grid.Rows.Count - 1; i >= 0; i--)
                    {
                        string code = CouponCalculations.NormalizeCode(grid.Rows[i]["coupon_code"]?.ToString());
                        if (code != wanted)
                            grid.Rows.RemoveAt(i);
                    }
                }

                int pinned = 0;
                foreach (DataRow line in grid.Rows)
                {
                    if (Convert.ToInt32(line["keep_order"]) == 1)
                        pinned++;
                }

                dgvAssigned.DataSource = null;
                BindCouponColumn(grid);
                dgvAssigned.DataSource = new DataView(grid) { Sort = "keep_order ASC, sort_rank ASC, customer_name ASC" };
                foreach (DataGridViewRow gridRow in dgvAssigned.Rows)
                {
                    if (gridRow.DataBoundItem is not DataRowView view)
                        continue;
                    bool kept = Convert.ToInt32(view["keep_order"]) == 1;
                    gridRow.DefaultCellStyle.BackColor = kept
                        ? Color.FromArgb(255, 247, 237)
                        : Color.White;
                }

                if (wanted.Length > 0)
                {
                    lblStatus.Text = wanted + " is assigned to " + grid.Rows.Count +
                        (grid.Rows.Count == 1 ? " number." : " numbers.") +
                        " Copy numbers copies this list.";
                }
                else if (pinned > 0)
                {
                    string stay = pinned == 1
                        ? " 1 assigned customer stays on this list after the rank changed."
                        : " " + pinned + " assigned customers stay on this list after the rank changed.";
                    lblStatus.Text = (lblStatus.Text ?? "").TrimEnd() + stay;
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Could not load assignments.";
                MessageBox.Show("Failed to load coupon assignments.\n" + ex.Message);
            }
        }

        void DgvAssigned_CouponClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
                return;
            if (dgvAssigned.Columns[e.ColumnIndex].Name != "coupon_code")
                return;

            dgvAssigned.CurrentCell = dgvAssigned.Rows[e.RowIndex].Cells[e.ColumnIndex];
            dgvAssigned.BeginEdit(true);
            if (dgvAssigned.EditingControl is ComboBox combo)
                combo.DroppedDown = true;
        }

        void DgvAssigned_CellEndEdit(object? sender, DataGridViewCellEventArgs e)
        {
            if (savingCouponCell || e.RowIndex < 0)
                return;
            if (dgvAssigned.Columns[e.ColumnIndex].Name != "coupon_code")
                return;

            DataGridViewRow gridRow = dgvAssigned.Rows[e.RowIndex];
            string typed = CouponCodeFromCell(gridRow.Cells["coupon_code"]?.Value);
            string previous = CouponCalculations.NormalizeCode(couponCellBeforeEdit);
            string phone = CouponCustomerAccess.NormalizePhone(gridRow.Cells["phone"]?.Value?.ToString());
            int.TryParse(gridRow.Cells["customer_id"]?.Value?.ToString(), out int customerId);
            int.TryParse(gridRow.Cells["id"]?.Value?.ToString(), out int existingId);
            int.TryParse(gridRow.Cells["rank"]?.Value?.ToString(), out int rank);
            if (typed == previous || phone.Length != 10 || customerId <= 0)
                return;
            if (typed.Length == 0)
            {
                if (previous.Length > 0)
                    gridRow.Cells["coupon_code"].Value = previous;
                return;
            }

            Action save = existingId > 0
                ? () => UpgradeCouponForCustomer(typed, phone, customerId, rank)
                : () => AssignCouponToCustomer(typed, phone, customerId, rank);
            if (!IsHandleCreated || IsDisposed)
            {
                save();
                return;
            }

            BeginInvoke(save);
        }

        void AssignCouponToCustomer(string typed, string phone, int customerId, int rank)
        {
            if (savingCouponCell || typed.Length == 0 || phone.Length != 10 || customerId <= 0)
                return;

            savingCouponCell = true;
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);

                int couponId;
                using (var find = new MySqlCommand(@"
SELECT id
FROM inv_coupons
WHERE coupon_code=@code
LIMIT 1", conn))
                {
                    find.Parameters.AddWithValue("@code", typed);
                    object? found = find.ExecuteScalar();
                    if (found == null || found == DBNull.Value)
                    {
                        ClearOpenCouponCell(phone);
                        MessageBox.Show("Coupon " + typed + " was not found. Create it on the Coupons tab.");
                        return;
                    }

                    couponId = Convert.ToInt32(found);
                }

                Dictionary<string, string> held = LoadCouponByPhone(conn);
                if (held.TryGetValue(phone, out string? already))
                {
                    MessageBox.Show(phone + " already has coupon " + already + ". One customer can have only one coupon.");
                    LoadAssignments();
                    return;
                }

                using (var insert = new MySqlCommand(
                    "INSERT INTO inv_coupon_phones (coupon_id, phone, customer_id, assign_note) VALUES (@id, @phone, @customerId, @note)", conn))
                {
                    insert.Parameters.AddWithValue("@id", couponId);
                    insert.Parameters.AddWithValue("@phone", phone);
                    insert.Parameters.AddWithValue("@customerId", customerId);
                    insert.Parameters.AddWithValue("@note", rank > 0 ? "Dropdown on rank " + rank : "Dropdown in the list");
                    insert.ExecuteNonQuery();
                }

                using (var mark = new MySqlCommand("UPDATE inv_coupons SET for_special=1 WHERE id=@id", conn))
                {
                    mark.Parameters.AddWithValue("@id", couponId);
                    mark.ExecuteNonQuery();
                }

                lblStatus.Text = typed + " assigned to " + phone + ".";
                LoadAssignments();
            }
            catch (Exception ex)
            {
                ClearOpenCouponCell(phone);
                MessageBox.Show("Failed to assign coupon.\n" + ex.Message);
            }
            finally
            {
                savingCouponCell = false;
            }
        }

        void UpgradeCouponForCustomer(string typed, string phone, int customerId, int rank)
        {
            if (savingCouponCell || typed.Length == 0 || phone.Length != 10 || customerId <= 0)
                return;

            savingCouponCell = true;
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);
                if (!TryFindCouponId(conn, typed, out int couponId))
                {
                    LoadAssignments();
                    MessageBox.Show("Coupon " + typed + " was not found. Create it on the Coupons tab.");
                    return;
                }

                Dictionary<string, (int Id, string Code)> held = LoadAssignmentByPhone(conn);
                if (!held.TryGetValue(phone, out var current) || current.Id <= 0)
                {
                    savingCouponCell = false;
                    AssignCouponToCustomer(typed, phone, customerId, rank);
                    return;
                }

                if (current.Code == CouponCalculations.NormalizeCode(typed))
                {
                    LoadAssignments();
                    return;
                }

                using (var update = new MySqlCommand(@"
UPDATE inv_coupon_phones
SET coupon_id=@id, phone=@phone, customer_id=@customerId, assign_note=@note
WHERE id=@rowId", conn))
                {
                    update.Parameters.AddWithValue("@id", couponId);
                    update.Parameters.AddWithValue("@phone", phone);
                    update.Parameters.AddWithValue("@customerId", customerId);
                    update.Parameters.AddWithValue("@note", TrimNote(rank > 0 ? "Dropdown upgrade on rank " + rank : "Dropdown upgrade"));
                    update.Parameters.AddWithValue("@rowId", current.Id);
                    update.ExecuteNonQuery();
                }

                MarkCouponSpecial(conn, null, couponId);
                lblStatus.Text = phone + " moved from " + current.Code + " to " + typed + ".";
                LoadAssignments();
            }
            catch (Exception ex)
            {
                LoadAssignments();
                MessageBox.Show("Failed to update coupon.\n" + ex.Message);
            }
            finally
            {
                savingCouponCell = false;
            }
        }

        void ClearOpenCouponCell(string phone)
        {
            foreach (DataGridViewRow row in dgvAssigned.Rows)
            {
                if (row.IsNewRow)
                    continue;
                string rowPhone = CouponCustomerAccess.NormalizePhone(row.Cells["phone"]?.Value?.ToString());
                if (rowPhone != phone)
                    continue;
                int.TryParse(row.Cells["id"]?.Value?.ToString(), out int existingId);
                if (existingId > 0)
                    continue;
                row.Cells["coupon_code"].Value = "";
                return;
            }
        }

        string CouponCodeFromCell(object? value)
        {
            if (value is CouponCodeItem item)
                return CouponCalculations.NormalizeCode(item.Code);

            string raw = (value?.ToString() ?? "").Trim();
            if (raw.Length == 0 || raw.Equals("Select", StringComparison.OrdinalIgnoreCase))
                return "";

            string code = CouponCalculations.NormalizeCode(raw);
            foreach (CouponChoice choice in loadedCoupons)
            {
                string choiceCode = CouponCalculations.NormalizeCode(choice.Code);
                if (choiceCode.Length == 0)
                    continue;
                if (string.Equals(choiceCode, code, StringComparison.Ordinal))
                    return choiceCode;
                string title = string.IsNullOrWhiteSpace(choice.Title) ? "" : " — " + choice.Title.Trim();
                if (string.Equals(choiceCode + title, raw, StringComparison.OrdinalIgnoreCase))
                    return choiceCode;
            }

            return code;
        }

        void BindCouponColumn(DataTable? grid)
        {
            if (dgvAssigned.Columns["coupon_code"] is not DataGridViewComboBoxColumn column)
                return;

            var items = new List<CouponCodeItem>
            {
                new CouponCodeItem { Code = "", Label = "Select" }
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
            foreach (CouponChoice choice in loadedCoupons)
            {
                string code = CouponCalculations.NormalizeCode(choice.Code);
                if (code.Length == 0 || !seen.Add(code))
                    continue;
                string title = string.IsNullOrWhiteSpace(choice.Title) ? "" : " — " + choice.Title.Trim();
                items.Add(new CouponCodeItem { Code = code, Label = code + title });
            }

            if (grid != null)
            {
                foreach (DataRow row in grid.Rows)
                {
                    string code = CouponCalculations.NormalizeCode(row["coupon_code"]?.ToString());
                    if (code.Length == 0 || !seen.Add(code))
                        continue;
                    items.Add(new CouponCodeItem { Code = code, Label = code });
                }
            }

            column.DataSource = null;
            column.DisplayMember = "Label";
            column.ValueMember = "Code";
            column.DataSource = items;
        }

        void ApplyRankRange()
        {
            if (reloadBusy || applyingRange)
                return;

            applyingRange = true;
            try
            {
                int from = int.TryParse(txtFrom.Text.Trim(), out int typedFrom) ? typedFrom : 1;
                int to = int.TryParse(txtTo.Text.Trim(), out int typedTo) ? typedTo : from;
                if (from < 1)
                    from = 1;
                if (to < 1)
                    to = 1;
                txtFrom.Text = from.ToString(CultureInfo.InvariantCulture);
                txtTo.Text = to.ToString(CultureInfo.InvariantCulture);
                if (from > to)
                {
                    lblStatus.Text = "From rank is after To rank.";
                    return;
                }
            }
            finally
            {
                applyingRange = false;
            }

            LoadTopCustomers();
        }

        void ShowRankRange(bool thisMonth)
        {
            string period = thisMonth ? "this month" : "all time";
            DataTable table = rankedCustomers ?? new DataTable();
            int askedFrom = int.TryParse(txtFrom.Text.Trim(), out int typedFrom) ? typedFrom : 1;
            int askedTo = int.TryParse(txtTo.Text.Trim(), out int typedTo) ? typedTo : askedFrom;
            (bool found, int fromRank, int toRank) = CouponCustomerAccess.ClipRankRange(askedFrom, askedTo, table.Rows.Count);

            var view = new DataView(table);
            if (table.Rows.Count == 0 || !found)
            {
                if (table.Columns.Contains("rank"))
                    view.RowFilter = "rank < 0";
                dgvTop.DataSource = view;
                lblStatus.Text = table.Rows.Count == 0
                    ? "No customers for " + period + "."
                    : "No customers in ranks " + askedFrom + "–" + askedTo + ". This list has " + table.Rows.Count + ".";
                LoadAssignments();
                ShowLastSendForFilter();
                return;
            }

            view.RowFilter = "rank >= " + fromRank + " AND rank <= " + toRank;
            dgvTop.DataSource = view;
            string asked = askedTo == toRank
                ? ""
                : " Asked through " + askedTo + ".";
            lblStatus.Text = "Showing " + view.Count + " customers, ranks " + fromRank + "–" + toRank +
                ", " + SortLabel() + " for " + period + "." + asked;
            LoadAssignments();
            ShowLastSendForFilter();
        }

        string SortSql()
        {
            return cmbSort.SelectedIndex switch
            {
                1 => "bill_count DESC, total_purchase DESC, phone",
                2 => "(last_purchase IS NULL), last_purchase DESC, total_purchase DESC, phone",
                _ => "total_purchase DESC, bill_count DESC, phone"
            };
        }

        string SortLabel()
        {
            return cmbSort.SelectedItem?.ToString() ?? "Highest purchase";
        }

        void TxtTop_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        bool TryPhonesInRankRange(
            out List<string> phones,
            out Dictionary<string, string> nameByPhone,
            out Dictionary<string, int> customerIdByPhone,
            out string band)
        {
            phones = new List<string>();
            nameByPhone = new Dictionary<string, string>();
            customerIdByPhone = new Dictionary<string, int>();
            int askedFrom = int.TryParse(txtFrom.Text.Trim(), out int typedFrom) ? typedFrom : 1;
            int askedTo = int.TryParse(txtTo.Text.Trim(), out int typedTo) ? typedTo : askedFrom;
            band = "ranks " + askedFrom + "–" + askedTo;
            DataTable ranked = rankedCustomers ?? new DataTable();
            (bool found, int fromRank, int toRank) = CouponCustomerAccess.ClipRankRange(
                askedFrom, askedTo, ranked.Rows.Count);
            if (!found)
                return false;

            var rankedRows = new List<DataRow>();
            foreach (DataRow row in ranked.Rows)
                rankedRows.Add(row);
            rankedRows.Sort((a, b) =>
            {
                int.TryParse(a["rank"]?.ToString(), out int left);
                int.TryParse(b["rank"]?.ToString(), out int right);
                return left.CompareTo(right);
            });

            foreach (DataRow row in rankedRows)
            {
                if (!int.TryParse(row["rank"]?.ToString(), out int rank))
                    continue;
                if (!CouponCustomerAccess.RankInBand(rank, fromRank, toRank))
                    continue;
                string phone = CouponCustomerAccess.NormalizePhone(row["phone"]?.ToString());
                if (phone.Length != 10 || phones.Contains(phone))
                    continue;
                if (!int.TryParse(row["id"]?.ToString(), out int customerId) || customerId <= 0)
                    continue;
                phones.Add(phone);
                customerIdByPhone[phone] = customerId;
                nameByPhone[phone] = row.Table.Columns.Contains("customer_name")
                    ? (row["customer_name"]?.ToString() ?? "").Trim()
                    : "";
            }

            return phones.Count > 0;
        }

        static Dictionary<string, string> LoadCouponByPhone(MySqlConnection conn)
        {
            var couponByPhone = new Dictionary<string, string>();
            foreach (KeyValuePair<string, (int Id, string Code)> row in LoadAssignmentByPhone(conn))
                couponByPhone[row.Key] = row.Value.Code;
            return couponByPhone;
        }

        static Dictionary<string, (int Id, string Code)> LoadAssignmentByPhone(MySqlConnection conn)
        {
            var byPhone = new Dictionary<string, (int Id, string Code)>();
            using var cmd = new MySqlCommand(@"
SELECT p.id, p.phone, c.coupon_code
FROM inv_coupon_phones p
INNER JOIN inv_coupons c ON c.id = p.coupon_id", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                string phone = CouponCustomerAccess.NormalizePhone(reader["phone"]?.ToString());
                if (phone.Length != 10 || byPhone.ContainsKey(phone))
                    continue;
                byPhone[phone] = (
                    Convert.ToInt32(reader["id"]),
                    CouponCalculations.NormalizeCode(reader["coupon_code"]?.ToString()));
            }

            return byPhone;
        }

        static bool TryFindCouponId(MySqlConnection conn, string code, out int couponId)
        {
            couponId = 0;
            using var find = new MySqlCommand(@"
SELECT id
FROM inv_coupons
WHERE coupon_code=@code
LIMIT 1", conn);
            find.Parameters.AddWithValue("@code", code);
            object? found = find.ExecuteScalar();
            if (found == null || found == DBNull.Value)
                return false;
            couponId = Convert.ToInt32(found);
            return couponId > 0;
        }

        static void MarkCouponSpecial(MySqlConnection conn, MySqlTransaction? tx, int couponId)
        {
            using var mark = tx == null
                ? new MySqlCommand("UPDATE inv_coupons SET for_special=1 WHERE id=@id", conn)
                : new MySqlCommand("UPDATE inv_coupons SET for_special=1 WHERE id=@id", conn, tx);
            mark.Parameters.AddWithValue("@id", couponId);
            mark.ExecuteNonQuery();
        }

        static string TrimNote(string note)
        {
            return note.Length <= 80 ? note : note.Substring(0, 80);
        }

        void UpdateRankGroup()
        {
            if (cmbCoupon.SelectedItem is not CouponChoice coupon || coupon.Id <= 0)
            {
                MessageBox.Show("Choose a coupon, then update this filter.");
                return;
            }

            if (!TryPhonesInRankRange(out List<string> phones, out _, out Dictionary<string, int> customerIdByPhone, out string band))
            {
                MessageBox.Show("No customers in " + band + ".");
                return;
            }

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);
                Dictionary<string, (int Id, string Code)> held = LoadAssignmentByPhone(conn);
                string selected = CouponCalculations.NormalizeCode(coupon.Code);
                int already = 0;
                int switching = 0;
                int adding = 0;
                foreach (string phone in phones)
                {
                    if (!held.TryGetValue(phone, out var row) || row.Id <= 0 || row.Code.Length == 0)
                        adding++;
                    else if (row.Code == selected)
                        already++;
                    else
                        switching++;
                }

                if (adding == 0 && switching == 0)
                {
                    lblStatus.Text = "No coupon change in " + band + ". They already have " + coupon.Code + ".";
                    MessageBox.Show("All " + phones.Count + " customers in " + band + " already have " + coupon.Code + ".");
                    return;
                }

                var ask = new StringBuilder();
                ask.Append("Set ").Append(coupon.Code).Append(" on ").Append(phones.Count)
                    .Append(phones.Count == 1 ? " customer (" : " customers (").Append(band).AppendLine(")?");
                if (switching > 0)
                    ask.Append(switching).AppendLine(switching == 1
                        ? " will switch off their current coupon."
                        : " will switch off their current coupon.");
                if (adding > 0)
                    ask.Append(adding).AppendLine(adding == 1
                        ? " has no coupon and will get this one."
                        : " have no coupon and will get this one.");
                if (already > 0)
                    ask.Append(already).Append(" already have ").Append(coupon.Code).Append(" and stay as they are.");

                if (MessageBox.Show(ask.ToString().Trim(), "Update filter", MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;

                using var tx = conn.BeginTransaction();
                int changed = 0;
                string note = TrimNote("Update button, " + band);
                foreach (string phone in phones)
                {
                    bool has = held.TryGetValue(phone, out var row);
                    if (has && row.Id > 0 && row.Code == selected)
                        continue;

                    if (has && row.Id > 0)
                    {
                        using var update = new MySqlCommand(@"
UPDATE inv_coupon_phones
SET coupon_id=@couponId, phone=@phone, customer_id=@customerId, assign_note=@note
WHERE id=@id", conn, tx);
                        update.Parameters.AddWithValue("@couponId", coupon.Id);
                        update.Parameters.AddWithValue("@phone", phone);
                        update.Parameters.AddWithValue("@customerId", customerIdByPhone[phone]);
                        update.Parameters.AddWithValue("@note", note);
                        update.Parameters.AddWithValue("@id", row.Id);
                        changed += update.ExecuteNonQuery();
                    }
                    else
                    {
                        using var insert = new MySqlCommand(@"
INSERT INTO inv_coupon_phones (coupon_id, phone, customer_id, assign_note)
VALUES (@couponId, @phone, @customerId, @note)", conn, tx);
                        insert.Parameters.AddWithValue("@couponId", coupon.Id);
                        insert.Parameters.AddWithValue("@phone", phone);
                        insert.Parameters.AddWithValue("@customerId", customerIdByPhone[phone]);
                        insert.Parameters.AddWithValue("@note", note);
                        changed += insert.ExecuteNonQuery();
                    }
                }

                MarkCouponSpecial(conn, tx, coupon.Id);
                tx.Commit();
                lblStatus.Text = coupon.Code + " updated on " + changed + " customers in " + band +
                    (already > 0 ? ". " + already + " already had it." : ".");
                LoadAssignments();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update coupons.\n" + ex.Message);
            }
        }

        void AssignRankGroup()
        {
            if (cmbCoupon.SelectedItem is not CouponChoice coupon || coupon.Id <= 0)
            {
                MessageBox.Show("Choose a coupon, then assign it.");
                return;
            }

            if (!TryPhonesInRankRange(out List<string> phones, out _, out Dictionary<string, int> customerIdByPhone, out string band))
            {
                MessageBox.Show("No customers in " + band + ".");
                return;
            }

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);
                Dictionary<string, string> couponByPhone = LoadCouponByPhone(conn);
                var fresh = new List<string>();
                foreach (string phone in phones)
                {
                    if (!couponByPhone.ContainsKey(phone))
                        fresh.Add(phone);
                }

                int already = phones.Count - fresh.Count;
                if (fresh.Count == 0)
                {
                    lblStatus.Text = "Everyone in " + band + " already has a coupon. Those assignments stay.";
                    MessageBox.Show("Everyone in " + band + " already has a coupon. Nothing was removed.");
                    return;
                }

                string keptNote = already > 0
                    ? "\n\n" + already + " already have a coupon and will stay as they are."
                    : "\n\nEach new customer can hold only this one coupon.";
                if (MessageBox.Show(
                        "Assign " + coupon.Code + " to " + fresh.Count + " new customers (" + band + ")?" + keptNote,
                        "Assign group",
                        MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;

                foreach (string phone in fresh)
                {
                    using var cmd = new MySqlCommand(@"
INSERT INTO inv_coupon_phones (coupon_id, phone, customer_id, assign_note)
VALUES (@couponId, @phone, @customerId, @note)", conn);
                    cmd.Parameters.AddWithValue("@couponId", coupon.Id);
                    cmd.Parameters.AddWithValue("@phone", phone);
                    cmd.Parameters.AddWithValue("@customerId", customerIdByPhone[phone]);
                    cmd.Parameters.AddWithValue("@note", "Assign button, " + band);
                    cmd.ExecuteNonQuery();
                }

                using (var mark = new MySqlCommand("UPDATE inv_coupons SET for_special=1 WHERE id=@id", conn))
                {
                    mark.Parameters.AddWithValue("@id", coupon.Id);
                    mark.ExecuteNonQuery();
                }

                lblStatus.Text = coupon.Code + " assigned to " + fresh.Count + " new customers in " + band +
                    (already > 0 ? ". " + already + " already assigned were left as they are." : ".");
                LoadAssignments();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to assign coupon.\n" + ex.Message);
            }
        }

        void RemoveRankGroup()
        {
            if (cmbCoupon.SelectedItem is not CouponChoice coupon || coupon.Id <= 0)
            {
                MessageBox.Show("Choose the coupon to remove.");
                return;
            }

            if (!TryPhonesInRankRange(out List<string> phones, out _, out Dictionary<string, int> customerIdByPhone, out string band))
            {
                MessageBox.Show("No customers in " + band + ".");
                return;
            }

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);
                Dictionary<string, string> couponByPhone = LoadCouponByPhone(conn);
                string selected = CouponCalculations.NormalizeCode(coupon.Code);
                int onThisCoupon = 0;
                foreach (string phone in phones)
                {
                    if (couponByPhone.TryGetValue(phone, out string? code) && code == selected)
                        onThisCoupon++;
                }

                if (onThisCoupon == 0)
                {
                    MessageBox.Show("None of these customers have " + coupon.Code + ".");
                    return;
                }

                if (MessageBox.Show(
                        "Remove " + coupon.Code + " from " + onThisCoupon + " numbers (" + band + ")?",
                        "Remove group",
                        MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;

                int removed = 0;
                foreach (string phone in phones)
                {
                    using var cmd = new MySqlCommand(
                        "DELETE FROM inv_coupon_phones WHERE coupon_id=@id AND customer_id=@customerId", conn);
                    cmd.Parameters.AddWithValue("@id", coupon.Id);
                    cmd.Parameters.AddWithValue("@customerId", customerIdByPhone[phone]);
                    removed += cmd.ExecuteNonQuery();
                }

                int missed = phones.Count - removed;
                lblStatus.Text = "Removed " + coupon.Code + " from " + removed + " numbers in " + band +
                    (missed > 0 ? ". " + missed + " were not on this coupon." : ".");
                LoadAssignments();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to remove coupon.\n" + ex.Message);
            }
        }

        static void StyleGrid(DataGridView grid)
        {
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AutoGenerateColumns = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Color.White;
            grid.RowHeadersVisible = false;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.GridColor = Color.Gainsboro;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersHeight = 32;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.EnableHeadersVisualStyles = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.ReadOnly = true;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            grid.DataError += (_, e) => e.ThrowException = false;
        }

        static DataGridViewTextBoxColumn Col(string name, string header, int weight)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                DataPropertyName = name,
                HeaderText = header,
                FillWeight = weight
            };
        }

        static DataGridViewTextBoxColumn MoneyCol(string name, string header, int weight)
        {
            DataGridViewTextBoxColumn column = Col(name, header, weight);
            column.DefaultCellStyle = new DataGridViewCellStyle { Format = "N2" };
            return column;
        }

        static DataGridViewTextBoxColumn DateCol(string name, string header)
        {
            DataGridViewTextBoxColumn column = Col(name, header, 16);
            column.DefaultCellStyle = new DataGridViewCellStyle
            {
                Format = "dd-MMM-yyyy",
                FormatProvider = CultureInfo.InvariantCulture
            };
            return column;
        }

        sealed class CopyableGrid : DataGridView
        {
            public Func<bool>? TryCopy { get; set; }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == (Keys.Control | Keys.C)
                    && !IsCurrentCellInEditMode
                    && TryCopy != null
                    && TryCopy())
                    return true;
                return base.ProcessCmdKey(ref msg, keyData);
            }
        }

        sealed class CouponCodeItem
        {
            public string Code { get; init; } = "";
            public string Label { get; init; } = "";
        }

        sealed class CouponChoice
        {
            public int Id { get; init; }
            public string Code { get; init; } = "";
            public string Title { get; init; } = "";
            public int UsesPerPhone { get; init; }
            public string Message { get; init; } = "";

            public override string ToString()
            {
                if (Id <= 0)
                    return string.IsNullOrWhiteSpace(Code) ? "Select" : Code;
                string title = string.IsNullOrWhiteSpace(Title) ? "" : " — " + Title;
                return Code + title + "  (" + CouponCustomerAccess.AllowedUses(UsesPerPhone) + " / phone)";
            }
        }
    }

    sealed class CouponSendReportForm : Form
    {
        readonly TextBox txtReport = new TextBox();

        public CouponSendReportForm(List<TopCustomersPage.SavedFilterReport> reports)
        {
            Text = "Send reports";
            StartPosition = FormStartPosition.CenterParent;
            Width = 920;
            Height = 640;
            MinimizeBox = false;
            Font = new Font("Segoe UI", 9F);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(12)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

            var list = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                Font = new Font("Segoe UI", 10F)
            };
            foreach (TopCustomersPage.SavedFilterReport report in reports)
                list.Items.Add(report);

            txtReport.Dock = DockStyle.Fill;
            txtReport.Multiline = true;
            txtReport.ReadOnly = true;
            txtReport.ScrollBars = ScrollBars.Both;
            txtReport.WordWrap = false;
            txtReport.Font = new Font("Segoe UI", 11F);
            txtReport.BackColor = Color.White;

            var buttons = new Panel { Dock = DockStyle.Fill };
            var empty = new Button { Text = "Empty", Dock = DockStyle.Left, Width = 120 };
            var copy = new Button { Text = "Copy", Dock = DockStyle.Right, Width = 120 };
            empty.Click += (_, _) =>
            {
                if (list.Items.Count == 0)
                    return;
                if (MessageBox.Show("Clear all saved reports?", "Empty", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                try
                {
                    using var conn = DB.GetConnection();
                    conn.Open();
                    DB.EnsureCouponSchema(conn);
                    using var cmd = new MySqlCommand("DELETE FROM inv_coupon_filter_reports", conn);
                    cmd.ExecuteNonQuery();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not empty reports.\n" + ex.Message);
                    return;
                }

                list.Items.Clear();
                txtReport.Clear();
            };
            copy.Click += (_, _) =>
            {
                if (txtReport.Text.Length == 0)
                    return;
                try
                {
                    Clipboard.SetText(txtReport.Text);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not copy.\n" + ex.Message);
                }
            };

            list.SelectedIndexChanged += (_, _) =>
            {
                txtReport.Text = list.SelectedItem is TopCustomersPage.SavedFilterReport report
                    ? report.Text
                    : "";
            };
            if (list.Items.Count > 0)
                list.SelectedIndex = 0;

            root.Controls.Add(list, 0, 0);
            root.Controls.Add(txtReport, 1, 0);
            buttons.Controls.Add(empty);
            buttons.Controls.Add(copy);
            root.Controls.Add(buttons, 0, 1);
            root.SetColumnSpan(buttons, 2);
            Controls.Add(root);
        }
    }

    sealed class SendNumbersConfirmForm : Form
    {
        public SendNumbersConfirmForm(string heading, IReadOnlyList<string> numbers)
        {
            Text = "Send";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Width = 420;
            Height = 480;
            Font = new Font("Segoe UI", 9F);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(12)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

            root.Controls.Add(new Label
            {
                Text = heading,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            var list = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Segoe UI", 12F),
                BackColor = Color.White,
                Text = string.Join(Environment.NewLine, numbers)
            };
            root.Controls.Add(list, 0, 1);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false
            };
            var send = new Button
            {
                Text = "Send",
                Width = 110,
                Height = 30,
                DialogResult = DialogResult.OK,
                Margin = new Padding(8, 4, 0, 0)
            };
            var cancel = new Button
            {
                Text = "Cancel",
                Width = 110,
                Height = 30,
                DialogResult = DialogResult.Cancel,
                Margin = new Padding(0, 4, 0, 0)
            };
            buttons.Controls.Add(send);
            buttons.Controls.Add(cancel);
            root.Controls.Add(buttons, 0, 2);
            AcceptButton = send;
            CancelButton = cancel;
            Controls.Add(root);
        }
    }
}
