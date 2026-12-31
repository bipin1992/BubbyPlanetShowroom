using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySql.Data.MySqlClient;

namespace BubbyPlanetShowroom
{
    public class SpecialCustomersPage : UserControl
    {
        const string OrderSelect = @"
SELECT
    o.id AS order_id,
    o.date_added,
    IFNULL(o.grand_total,0) AS grand_total,
    IFNULL(o.special_return_open,0) AS special_return_open,
    IFNULL(o.special_return_note,'') AS note,
    IFNULL(o.special_return_by,'') AS opened_by,
    o.special_return_at,
    c.id AS customer_id,
    TRIM(CONCAT(IFNULL(c.first_name,''), ' ', IFNULL(c.sur_name,''))) AS customer_name,
    TRIM(IFNULL(c.phone,'')) AS phone,
    IFNULL((
        SELECT SUM(od.qty - IFNULL(od.return_qty,0))
        FROM inv_order_details od
        WHERE od.order_id = o.id
    ),0) AS remaining_qty
FROM inv_orders o
INNER JOIN inv_customers c ON c.id = o.customer_id
";

        readonly string currentRole;
        readonly TextBox txtSearch = new TextBox();
        readonly TextBox txtRewardNote = new TextBox();
        readonly TextBox txtReturnNote = new TextBox();
        readonly TextBox txtReturnOrderId = new TextBox();
        readonly NumericUpDown nudRewardPercent = new NumericUpDown();
        readonly Label lblTitle = new Label();
        readonly Label lblReward = new Label();
        readonly Label lblOrders = new Label();
        readonly Label lblStatus = new Label();
        readonly DataGridView dgvCustomers = new DataGridView();
        readonly DataGridView dgvOrders = new DataGridView();
        readonly DataGridView dgvResets = new DataGridView();
        readonly TabControl featureTabs = new TabControl();
        readonly Button btnFind;
        readonly Button btnResetReward;
        readonly Button btnAllowReturn;
        readonly Button btnCloseReturn;
        readonly Button btnOpenSpecials;

        int selectedCustomerId;
        string selectedPhone = "";
        string selectedName = "";
        int pendingHighlight;
        bool bindingCustomers;
        bool loadingCustomer;
        bool bindingOrders;
        bool showingOpenSpecials;
        bool returnListLoaded;
        TabPage? returnTabPage;

        bool IsMaster =>
            string.Equals(currentRole, "Master Admin", StringComparison.OrdinalIgnoreCase);

        public SpecialCustomersPage(string role = "")
        {
            currentRole = (role ?? "").Trim();
            btnFind = MakeButton("Find", 90, Color.FromArgb(15, 23, 42), Color.White);
            btnResetReward = MakeButton("Reset reward", 140, Color.FromArgb(180, 83, 9), Color.White);
            btnAllowReturn = MakeButton("Allow special return", 180, Color.FromArgb(22, 163, 74), Color.White);
            btnCloseReturn = MakeButton("Close special return", 170, Color.FromArgb(71, 85, 105), Color.White);
            btnOpenSpecials = MakeButton("Open specials", 130, Color.FromArgb(14, 116, 144), Color.White);

            Build();
            if (!IsMaster)
            {
                lblTitle.Text = "Special Customers — sirf Master Admin";
                txtSearch.Enabled = false;
                txtRewardNote.Enabled = false;
                txtReturnNote.Enabled = false;
                txtReturnOrderId.Enabled = false;
                nudRewardPercent.Enabled = false;
                btnFind.Enabled = false;
                btnResetReward.Enabled = false;
                btnAllowReturn.Enabled = false;
                btnCloseReturn.Enabled = false;
                btnOpenSpecials.Enabled = false;
                dgvCustomers.Enabled = false;
                dgvOrders.Enabled = false;
                return;
            }

            featureTabs.SelectedIndexChanged += (_, _) =>
            {
                if (featureTabs.SelectedTab != returnTabPage || returnListLoaded || selectedCustomerId > 0)
                    return;
                returnListLoaded = true;
                try
                {
                    ShowOpenSpecials();
                }
                catch (Exception ex)
                {
                    SetStatus(ex.Message, Tone.Error);
                }
            };
        }

        void Build()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.White,
                Padding = new Padding(8, 4, 8, 4)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));

            lblTitle.Dock = DockStyle.Fill;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            lblTitle.Text = "Special Customers";

            var searchBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Color.White
            };
            txtSearch.Width = 280;
            txtSearch.Height = 30;
            txtSearch.Margin = new Padding(0, 0, 8, 0);
            txtSearch.PlaceholderText = "Mobile, naam, ya order id";
            txtSearch.MaxLength = 80;
            txtSearch.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter)
                    return;
                e.SuppressKeyPress = true;
                Find();
            };
            btnFind.Click += (_, _) => Find();
            btnOpenSpecials.Click += (_, _) =>
            {
                try
                {
                    ShowOpenSpecials();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
            };
            searchBar.Controls.Add(txtSearch);
            searchBar.Controls.Add(btnFind);

            featureTabs.Dock = DockStyle.Fill;
            featureTabs.Font = new Font("Segoe UI", 9.5f);
            var rewardTab = new TabPage("Reward Reset") { BackColor = Color.White, Padding = new Padding(8, 8, 8, 4) };
            returnTabPage = new TabPage("Return") { BackColor = Color.White, Padding = new Padding(8, 8, 8, 4) };
            featureTabs.TabPages.Add(rewardTab);
            featureTabs.TabPages.Add(returnTabPage);

            var left = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.White
            };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            StyleGrid(dgvCustomers);
            dgvCustomers.Columns.Add(Col("id", "ID", 12));
            dgvCustomers.Columns["id"].Visible = false;
            dgvCustomers.Columns.Add(Col("customer_name", "Customer", 55));
            dgvCustomers.Columns.Add(Col("phone", "Mobile", 33));
            dgvCustomers.SelectionChanged += (_, _) =>
            {
                if (bindingCustomers || loadingCustomer)
                    return;
                pendingHighlight = 0;
                LoadSelectedCustomer();
            };

            var rewardPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(12, 8, 0, 0)
            };
            rewardPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            rewardPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 108F));
            rewardPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            rewardPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            rewardPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var lblRewardTitle = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Jo % diya hai, jaise 2, woh DB me save hota hai",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            lblReward.Dock = DockStyle.Fill;
            lblReward.Text = "Customer select karo.";
            lblReward.ForeColor = Color.FromArgb(51, 65, 85);
            txtRewardNote.Dock = DockStyle.Fill;
            txtRewardNote.PlaceholderText = "Note (optional) — kyun reset kiya";
            txtRewardNote.MaxLength = 200;
            nudRewardPercent.DecimalPlaces = 2;
            nudRewardPercent.Minimum = 0;
            nudRewardPercent.Maximum = 100;
            nudRewardPercent.Increment = 0.5m;
            nudRewardPercent.Width = 72;
            nudRewardPercent.Height = 28;
            nudRewardPercent.TextAlign = HorizontalAlignment.Center;
            var rewardButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            var lblGiven = new Label
            {
                Text = "Diya %",
                AutoSize = false,
                Width = 58,
                Height = 28,
                TextAlign = ContentAlignment.MiddleLeft
            };
            btnResetReward.Click += (_, _) => ResetReward();
            rewardButtons.Controls.Add(lblGiven);
            rewardButtons.Controls.Add(nudRewardPercent);
            rewardButtons.Controls.Add(btnResetReward);

            StyleGrid(dgvResets);
            dgvResets.Columns.Add(Col("when_text", "When", 20));
            dgvResets.Columns.Add(Col("reward_percent", "Given %", 12, "0.##"));
            dgvResets.Columns.Add(Col("cleared_amount", "Cleared ₹", 14, "0.00"));
            dgvResets.Columns.Add(Col("previous_order_id", "From #", 10));
            dgvResets.Columns.Add(Col("reset_to_order_id", "To #", 10));
            dgvResets.Columns.Add(Col("note", "Note", 20));
            dgvResets.Columns.Add(Col("created_by", "By", 14));

            rewardPanel.Controls.Add(lblRewardTitle, 0, 0);
            rewardPanel.Controls.Add(lblReward, 0, 1);
            rewardPanel.Controls.Add(txtRewardNote, 0, 2);
            rewardPanel.Controls.Add(rewardButtons, 0, 3);
            rewardPanel.Controls.Add(dgvResets, 0, 4);

            left.Controls.Add(dgvCustomers, 0, 0);
            left.Controls.Add(rewardPanel, 1, 0);
            rewardTab.Controls.Add(left);

            var right = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4
            };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));

            lblOrders.Dock = DockStyle.Fill;
            lblOrders.Text = "Bills";
            lblOrders.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblOrders.TextAlign = ContentAlignment.MiddleLeft;

            StyleGrid(dgvOrders);
            dgvOrders.Columns.Add(Col("order_id", "Order", 10));
            dgvOrders.Columns.Add(Col("bill_date", "Date", 12));
            dgvOrders.Columns.Add(Col("days", "Days", 8));
            dgvOrders.Columns.Add(Col("grand_total", "Amount", 12, "0.00"));
            dgvOrders.Columns.Add(Col("window", "Window", 14));
            dgvOrders.Columns.Add(Col("remaining_qty", "Left", 8));
            dgvOrders.Columns.Add(Col("customer_name", "Customer", 16));
            dgvOrders.Columns.Add(Col("phone", "Mobile", 12));
            dgvOrders.Columns.Add(Col("note", "Note", 14));
            dgvOrders.Columns.Add(Col("opened_by", "Opened by", 14));
            dgvOrders.Columns.Add(Col("customer_id", "CustomerId", 8));
            dgvOrders.Columns["customer_id"].Visible = false;
            dgvOrders.CellFormatting += OrderGrid_CellFormatting;
            dgvOrders.SelectionChanged += (_, _) =>
            {
                if (bindingOrders)
                    return;
                int id = SelectedOrderId();
                if (id > 0)
                    txtReturnOrderId.Text = id.ToString();
            };
            dgvOrders.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0)
                    return;
                int customerId = CellInt(dgvOrders.Rows[e.RowIndex], "customer_id");
                int orderId = CellInt(dgvOrders.Rows[e.RowIndex], "order_id");
                if (customerId <= 0)
                    return;
                pendingHighlight = orderId;
                try
                {
                    BindCustomers(QueryCustomerById(customerId));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
            };

            txtReturnNote.Dock = DockStyle.Fill;
            txtReturnNote.Margin = new Padding(0, 4, 0, 4);
            txtReturnNote.MinimumSize = new Size(0, 24);
            txtReturnNote.PlaceholderText = "Special return note (optional)";
            txtReturnNote.MaxLength = 200;

            var returnButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            txtReturnOrderId.Width = 110;
            txtReturnOrderId.Height = 28;
            txtReturnOrderId.MaxLength = 12;
            txtReturnOrderId.PlaceholderText = "Order id";
            btnAllowReturn.Click += (_, _) => AllowSpecialReturn();
            btnCloseReturn.Click += (_, _) => CloseSpecialReturn();
            returnButtons.Controls.Add(txtReturnOrderId);
            returnButtons.Controls.Add(btnAllowReturn);
            returnButtons.Controls.Add(btnCloseReturn);
            returnButtons.Controls.Add(btnOpenSpecials);

            var hint = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(100, 116, 139),
                TextAlign = ContentAlignment.TopLeft,
                Text = "Order id likho, phir Allow special return. Uske baad Return menu me wahi order id daalo."
            };

            right.Controls.Add(lblOrders, 0, 0);
            right.Controls.Add(dgvOrders, 0, 1);
            right.Controls.Add(txtReturnNote, 0, 2);
            var actionHost = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2
            };
            actionHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            actionHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            actionHost.Controls.Add(returnButtons, 0, 0);
            actionHost.Controls.Add(hint, 0, 1);
            right.Controls.Add(actionHost, 0, 3);
            returnTabPage.Controls.Add(right);

            lblStatus.Dock = DockStyle.Fill;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblStatus.Text = "Master Admin only.";

            root.Controls.Add(lblTitle, 0, 0);
            root.Controls.Add(searchBar, 0, 1);
            root.Controls.Add(featureTabs, 0, 2);
            root.Controls.Add(lblStatus, 0, 3);
            Controls.Add(root);

            ShowOrders(NewOrderTable());
            dgvResets.DataSource = NewResetTable();
        }

        void Find()
        {
            if (!EnsureMaster())
                return;

            string query = txtSearch.Text.Trim();
            if (query.Length == 0)
            {
                if (featureTabs.SelectedTab == returnTabPage)
                    ShowOpenSpecials();
                else
                    SetStatus("Mobile ya naam likho.");
                return;
            }

            try
            {
                if (IsAllDigits(query) && query.Length != 10 && int.TryParse(query, out int orderId))
                {
                    FindByOrder(orderId);
                    return;
                }

                if (IsAllDigits(query) && query.Length == 10)
                {
                    DataTable found = QueryCustomers(
                        @"SELECT id,
                                 TRIM(CONCAT(IFNULL(first_name,''), ' ', IFNULL(sur_name,''))) AS customer_name,
                                 TRIM(IFNULL(phone,'')) AS phone
                          FROM inv_customers
                          WHERE phone=@phone OR TRIM(phone)=@phone
                          ORDER BY id DESC
                          LIMIT 40",
                        ("@phone", query));
                    if (found.Rows.Count == 0 && int.TryParse(query, out int asOrder))
                    {
                        FindByOrder(asOrder);
                        return;
                    }

                    BindCustomers(found);
                    return;
                }

                string safe = query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
                BindCustomers(QueryCustomers(
                    @"SELECT id,
                             TRIM(CONCAT(IFNULL(first_name,''), ' ', IFNULL(sur_name,''))) AS customer_name,
                             TRIM(IFNULL(phone,'')) AS phone
                      FROM inv_customers
                      WHERE TRIM(CONCAT(IFNULL(first_name,''), ' ', IFNULL(sur_name,''))) LIKE @name ESCAPE '\\'
                      ORDER BY id DESC
                      LIMIT 40",
                    ("@name", "%" + safe + "%")));
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Special Customers", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void FindByOrder(int orderId)
        {
            DataTable found = QueryCustomers(
                @"SELECT c.id,
                         TRIM(CONCAT(IFNULL(c.first_name,''), ' ', IFNULL(c.sur_name,''))) AS customer_name,
                         TRIM(IFNULL(c.phone,'')) AS phone
                  FROM inv_orders o
                  INNER JOIN inv_customers c ON c.id = o.customer_id
                  WHERE o.id=@id
                  LIMIT 1",
                ("@id", orderId));
            if (found.Rows.Count == 0)
            {
                SetStatus("Order " + orderId + " nahi mila.", Tone.Error);
                return;
            }

            pendingHighlight = orderId;
            BindCustomers(found);
        }

        DataTable QueryCustomerById(int customerId)
        {
            return QueryCustomers(
                @"SELECT id,
                         TRIM(CONCAT(IFNULL(first_name,''), ' ', IFNULL(sur_name,''))) AS customer_name,
                         TRIM(IFNULL(phone,'')) AS phone
                  FROM inv_customers
                  WHERE id=@id
                  LIMIT 1",
                ("@id", customerId));
        }

        DataTable QueryCustomers(string sql, params (string name, object value)[] args)
        {
            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureSpecialCustomerSchema(conn);
            return FillTable(conn, sql, null, args);
        }

        void BindCustomers(DataTable customers)
        {
            bindingCustomers = true;
            dgvCustomers.DataSource = customers;
            dgvCustomers.ClearSelection();
            bindingCustomers = false;

            if (customers.Rows.Count == 0)
            {
                ClearCustomer();
                SetStatus("Koi customer nahi mila.", Tone.Error);
                return;
            }

            loadingCustomer = true;
            dgvCustomers.Rows[0].Selected = true;
            loadingCustomer = false;
            LoadSelectedCustomer();
            SetStatus(customers.Rows.Count + " customer mile.");
        }

        void LoadSelectedCustomer()
        {
            int customerId = SelectedCustomerId();
            if (customerId <= 0)
                return;

            int highlight = pendingHighlight;
            pendingHighlight = 0;
            try
            {
                LoadCustomer(customerId, highlight);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Special Customers", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void LoadCustomer(int customerId, int highlightOrderId)
        {
            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureSpecialCustomerSchema(conn);

            using var cmd = Command(@"
                SELECT id,
                       TRIM(CONCAT(IFNULL(first_name,''), ' ', IFNULL(sur_name,''))) AS customer_name,
                       TRIM(IFNULL(phone,'')) AS phone
                FROM inv_customers
                WHERE id=@id
                LIMIT 1", conn, null);
            cmd.Parameters.AddWithValue("@id", customerId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
            {
                ClearCustomer();
                SetStatus("Customer nahi mila.", Tone.Error);
                return;
            }

            selectedCustomerId = Convert.ToInt32(reader["id"]);
            selectedName = reader["customer_name"]?.ToString()?.Trim() ?? "";
            string storedPhone = reader["phone"]?.ToString()?.Trim() ?? "";
            string digits = Digits(storedPhone);
            selectedPhone = digits.Length == 10 ? digits : "";
            reader.Close();

            showingOpenSpecials = false;
            lblOrders.Text = "Bills — " + (selectedName.Length == 0 ? "Customer" : selectedName);
            FillReward(conn);
            FillResetHistory(conn);

            string orderSql = OrderSelect + (selectedPhone.Length == 10
                ? "WHERE c.phone=@phone OR TRIM(c.phone)=@phone ORDER BY o.id DESC LIMIT 60"
                : "WHERE c.id=@id ORDER BY o.id DESC LIMIT 60");
            DataTable raw = selectedPhone.Length == 10
                ? FillTable(conn, orderSql, null, ("@phone", selectedPhone))
                : FillTable(conn, orderSql, null, ("@id", selectedCustomerId));
            ShowOrders(ProjectOrders(raw));
            if (highlightOrderId > 0)
                SelectOrder(highlightOrderId);
        }

        void FillReward(MySqlConnection conn)
        {
            if (!SpecialCustomerRules.IsRewardMobile(selectedPhone))
            {
                lblReward.Text =
                    DisplayName() + "\r\n" +
                    (selectedPhone.Length == 0 ? "Mobile nahi hai." : selectedPhone) +
                    "\r\n\r\nReward sirf 10 digit mobile par track hota hai.";
                return;
            }

            RewardSnapshot reward = ReadReward(conn, selectedPhone, null);
            string lastText = reward.LastOrderId <= 0
                ? "Abhi tak system me reward redeem nahi hua."
                : "Last reward order: #" + reward.LastOrderId;
            decimal savedPercent = ReadManualRewardPercent(conn, selectedPhone);
            string savedText = savedPercent > 0
                ? "\r\nDB me saved manual reward: " + savedPercent.ToString("0.##") + "%"
                : "\r\nDB me manual reward abhi saved nahi hai.";
            lblReward.Text =
                DisplayName() + "\r\n" +
                selectedPhone + "\r\n" +
                "Reward ke liye jama: ₹" + reward.PendingAmount.ToString("N2") + "\r\n" +
                lastText + "    Latest bill: #" + reward.LatestOrderId +
                savedText;
        }

        void FillResetHistory(MySqlConnection conn)
        {
            if (!SpecialCustomerRules.IsRewardMobile(selectedPhone))
            {
                dgvResets.DataSource = NewResetTable();
                return;
            }

            DataTable raw = FillTable(conn, @"
                SELECT created_at, IFNULL(reward_percent,0) AS reward_percent, cleared_amount,
                       previous_order_id, reset_to_order_id,
                       IFNULL(note,'') AS note, created_by
                FROM inv_reward_resets
                WHERE phone=@phone
                ORDER BY id DESC
                LIMIT 8", null, ("@phone", selectedPhone));

            DataTable view = NewResetTable();
            foreach (DataRow rawRow in raw.Rows)
            {
                DataRow row = view.NewRow();
                row["when_text"] = Convert.ToDateTime(rawRow["created_at"]).ToString("dd-MM-yyyy HH:mm");
                row["reward_percent"] = Convert.ToDecimal(rawRow["reward_percent"]);
                row["cleared_amount"] = Convert.ToDecimal(rawRow["cleared_amount"]);
                row["previous_order_id"] = Convert.ToInt32(rawRow["previous_order_id"]);
                row["reset_to_order_id"] = Convert.ToInt32(rawRow["reset_to_order_id"]);
                row["note"] = rawRow["note"]?.ToString() ?? "";
                row["created_by"] = rawRow["created_by"]?.ToString() ?? "";
                view.Rows.Add(row);
            }

            dgvResets.DataSource = view;
        }

        void ShowOpenSpecials()
        {
            if (!IsMaster)
                return;

            using var conn = DB.GetConnection();
            conn.Open();
            DB.EnsureSpecialCustomerSchema(conn);
            DataTable raw = FillTable(conn, OrderSelect + @"
WHERE IFNULL(o.special_return_open,0)=1
ORDER BY o.special_return_at DESC, o.id DESC
LIMIT 100", null);
            showingOpenSpecials = true;
            lblOrders.Text = "Open special returns";
            ShowOrders(ProjectOrders(raw));
            SetStatus(raw.Rows.Count == 0
                ? "Koi special return open nahi hai."
                : raw.Rows.Count + " special return open hain. Double-click se customer khulega.");
        }

        void ResetReward()
        {
            if (!EnsureMaster())
                return;
            if (selectedCustomerId <= 0)
            {
                SetStatus("Pehle customer select karo.", Tone.Error);
                return;
            }
            if (!SpecialCustomerRules.IsRewardMobile(selectedPhone))
            {
                MessageBox.Show(
                    "Reward sirf 10 digit mobile par track hota hai. Is customer ka reward reset nahi ho sakta.",
                    "Reset reward",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            RewardSnapshot preview;
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureSpecialCustomerSchema(conn);
                preview = ReadReward(conn, selectedPhone, null);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Reset reward", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            decimal givenPercent = nudRewardPercent.Value;
            if (!SpecialCustomerRules.IsManualRewardPercent(givenPercent))
            {
                MessageBox.Show(
                    "Jo reward percent diya hai woh likho, jaise 2.",
                    "Reset reward",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            bool willClear = SpecialCustomerRules.CanResetReward(preview.LastOrderId, preview.LatestOrderId);
            string note = NoteText(txtRewardNote);
            string clearLine = willClear
                ? "Jama purchase ₹" + preview.PendingAmount.ToString("N2") + " agle reward me nahi ginegi."
                : "Reward ginti pehle se reset hai. Sirf yeh percent DB me save hoga.";
            DialogResult confirm = MessageBox.Show(
                DisplayName() + "\n" + selectedPhone + "\n\n" +
                "Manual reward: " + givenPercent.ToString("0.##") + "%\n" +
                "Last reward order: #" + preview.LastOrderId + "\n" +
                "Latest bill: #" + preview.LatestOrderId + "\n\n" +
                "Yeh " + givenPercent.ToString("0.##") + "% customer par DB me save hoga.\n" +
                clearLine + "\n" +
                "Bill ya payment change nahi hogi.\n\n" +
                "Save karein?",
                "Reset reward",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes)
                return;

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureSpecialCustomerSchema(conn);
                using var tx = conn.BeginTransaction();
                RewardSnapshot current = ReadReward(conn, selectedPhone, tx);
                bool moveCutoff = SpecialCustomerRules.CanResetReward(current.LastOrderId, current.LatestOrderId);
                int newLast = moveCutoff ? current.LatestOrderId : Math.Max(current.LastOrderId, current.LatestOrderId);
                decimal cleared = moveCutoff ? current.PendingAmount : 0m;

                using (var update = Command(@"
                    UPDATE inv_customers
                    SET reward_last_order_id=@last,
                        manual_reward_percent=@percent,
                        reward_return_adjust=CASE WHEN @clear = 1 THEN 0 ELSE reward_return_adjust END
                    WHERE id=@id OR phone=@phone OR TRIM(phone)=@phone", conn, tx))
                {
                    update.Parameters.AddWithValue("@last", newLast);
                    update.Parameters.AddWithValue("@percent", givenPercent);
                    update.Parameters.AddWithValue("@clear", moveCutoff ? 1 : 0);
                    update.Parameters.AddWithValue("@id", selectedCustomerId);
                    update.Parameters.AddWithValue("@phone", selectedPhone);
                    if (update.ExecuteNonQuery() == 0)
                        throw new InvalidOperationException("Customer ka reward DB me update nahi hua.");
                }

                string name = selectedName.Trim();
                if (name.Length == 0)
                    name = selectedPhone;
                if (name.Length > 160)
                    name = name.Substring(0, 160);

                using (var insert = Command(@"
                    INSERT INTO inv_reward_resets
                        (phone, customer_name, previous_order_id, reset_to_order_id, cleared_amount, reward_percent, note, created_by)
                    VALUES
                        (@phone, @name, @prev, @toId, @amount, @percent, @note, @by)", conn, tx))
                {
                    insert.Parameters.AddWithValue("@phone", selectedPhone);
                    insert.Parameters.AddWithValue("@name", name);
                    insert.Parameters.AddWithValue("@prev", current.LastOrderId);
                    insert.Parameters.AddWithValue("@toId", newLast);
                    insert.Parameters.AddWithValue("@amount", cleared);
                    insert.Parameters.AddWithValue("@percent", givenPercent);
                    insert.Parameters.AddWithValue("@note", note.Length == 0 ? DBNull.Value : note);
                    insert.Parameters.AddWithValue("@by", Actor());
                    insert.ExecuteNonQuery();
                }

                tx.Commit();
                txtRewardNote.Clear();
                SetStatus("DB update ho gaya. Manual reward " + givenPercent.ToString("0.##") + "% save hai." +
                    (cleared > 0 ? " ₹" + cleared.ToString("N2") + " ki purani purchase agle reward me nahi ginegi." : ""), Tone.Ok);
                LoadCustomer(selectedCustomerId, 0);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Reset reward", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void AllowSpecialReturn()
        {
            if (!EnsureMaster())
                return;

            int orderId = OrderIdForReturn();
            if (orderId <= 0)
            {
                SetStatus("Order id likho, ya bill select karo.", Tone.Error);
                return;
            }

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureSpecialCustomerSchema(conn);
                DataTable raw = FillTable(conn, OrderSelect + "WHERE o.id=@id LIMIT 1", null, ("@id", orderId));
                if (raw.Rows.Count == 0)
                {
                    MessageBox.Show("Order nahi mila.");
                    return;
                }

                DataRow row = raw.Rows[0];
                DateTime orderDate = Convert.ToDateTime(row["date_added"]);
                bool alreadyOpen = CouponCalculations.ToBool(row["special_return_open"]);
                int remaining = ToQty(row["remaining_qty"]);
                string customer = row["customer_name"]?.ToString()?.Trim() ?? "";
                bool windowOpen = SpecialCustomerRules.IsWithinReturnWindow(orderDate, DateTime.Now);

                if (remaining <= 0)
                {
                    MessageBox.Show(
                        "Is bill par return karne ko item nahi bacha.",
                        "Special return",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                if (alreadyOpen)
                {
                    MessageBox.Show(
                        "Order #" + orderId + " par special return pehle se open hai.\nReturn tab me yeh order id daal sakte ho.",
                        "Special return",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                string note = NoteText(txtReturnNote);
                string ask = windowOpen
                    ? "Order #" + orderId + " ka return window abhi open hai.\n7 din ke andar normal return ho sakta hai.\n\nPhir bhi special allow save karein, taaki window band hone ke baad bhi return ho sake?"
                    : "Order #" + orderId + "\n" + customer + "\nBill: " + orderDate.ToString("dd-MM-yyyy") +
                      "\nWindow band ho chuka hai (" + SpecialCustomerRules.DaysSinceBill(orderDate, DateTime.Now) + " din).\n\n" +
                      "Special return allow karun?\nReturn tab me yeh order id daalne par return ho jayega.\nBill delete nahi hogi.";

                if (MessageBox.Show(ask, "Special return", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                using var update = Command(@"
                    UPDATE inv_orders
                    SET special_return_open=1,
                        special_return_note=@note,
                        special_return_at=NOW(),
                        special_return_by=@by
                    WHERE id=@id", conn, null);
                update.Parameters.AddWithValue("@note", note.Length == 0 ? DBNull.Value : note);
                update.Parameters.AddWithValue("@by", Actor());
                update.Parameters.AddWithValue("@id", orderId);
                update.ExecuteNonQuery();

                txtReturnNote.Clear();
                txtReturnOrderId.Text = orderId.ToString();
                int customerId = Convert.ToInt32(row["customer_id"]);
                pendingHighlight = orderId;
                BindCustomers(QueryCustomerById(customerId));
                SetStatus("Order #" + orderId + " ka special return open hai. Return tab me yahi order id daalo.", Tone.Ok);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Special return", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void CloseSpecialReturn()
        {
            if (!EnsureMaster())
                return;

            int orderId = OrderIdForReturn();
            if (orderId <= 0)
            {
                SetStatus("Order id likho, ya bill select karo.", Tone.Error);
                return;
            }

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureSpecialCustomerSchema(conn);
                using (var check = Command(
                    "SELECT IFNULL(special_return_open,0) FROM inv_orders WHERE id=@id LIMIT 1", conn, null))
                {
                    check.Parameters.AddWithValue("@id", orderId);
                    object result = check.ExecuteScalar();
                    if (result == null || result == DBNull.Value)
                    {
                        MessageBox.Show("Order nahi mila.");
                        return;
                    }

                    if (!CouponCalculations.ToBool(result))
                    {
                        MessageBox.Show("Order #" + orderId + " par special return open nahi hai.");
                        return;
                    }
                }

                if (MessageBox.Show(
                        "Order #" + orderId + " ka special return band karun?\nUske baad 7 din se purani bill par return nahi hoga.",
                        "Special return",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                using var update = Command(
                    "UPDATE inv_orders SET special_return_open=0 WHERE id=@id", conn, null);
                update.Parameters.AddWithValue("@id", orderId);
                update.ExecuteNonQuery();
                SetStatus("Order #" + orderId + " ka special return band ho gaya.", Tone.Ok);
                RefreshAfterOrderChange(orderId);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Special return", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void RefreshAfterOrderChange(int orderId)
        {
            if (showingOpenSpecials)
                ShowOpenSpecials();
            else if (selectedCustomerId > 0)
                LoadCustomer(selectedCustomerId, orderId);
            else
                ShowOpenSpecials();
        }

        static RewardSnapshot ReadReward(MySqlConnection conn, string phone, MySqlTransaction? tx)
        {
            int last = 0;
            using (var cmd = Command(@"
                SELECT IFNULL(MIN(reward_last_order_id),0)
                FROM inv_customers
                WHERE phone=@phone OR TRIM(phone)=@phone", conn, tx))
            {
                cmd.Parameters.AddWithValue("@phone", phone);
                last = ToInt(cmd.ExecuteScalar());
            }

            int latest = 0;
            using (var cmd = Command(@"
                SELECT IFNULL(MAX(o.id),0)
                FROM inv_orders o
                INNER JOIN inv_customers c ON c.id = o.customer_id
                WHERE c.phone=@phone OR TRIM(c.phone)=@phone", conn, tx))
            {
                cmd.Parameters.AddWithValue("@phone", phone);
                latest = ToInt(cmd.ExecuteScalar());
            }

            decimal pending = 0;
            using (var cmd = Command(@"
                SELECT IFNULL(SUM(o.grand_total),0)
                FROM inv_orders o
                INNER JOIN inv_customers c ON c.id = o.customer_id
                WHERE (c.phone=@phone OR TRIM(c.phone)=@phone)
                  AND o.id > @last", conn, tx))
            {
                cmd.Parameters.AddWithValue("@phone", phone);
                cmd.Parameters.AddWithValue("@last", last);
                object result = cmd.ExecuteScalar();
                if (result != null && result != DBNull.Value)
                    pending = Convert.ToDecimal(result);
            }

            using (var cmd = Command(@"
                SELECT IFNULL(MIN(reward_return_adjust),0)
                FROM inv_customers
                WHERE phone=@phone OR TRIM(phone)=@phone", conn, tx))
            {
                cmd.Parameters.AddWithValue("@phone", phone);
                object result = cmd.ExecuteScalar();
                if (result != null && result != DBNull.Value)
                    pending += Convert.ToDecimal(result);
            }

            return new RewardSnapshot(last, latest, pending);
        }

        DataTable ProjectOrders(DataTable raw)
        {
            DataTable view = NewOrderTable();
            foreach (DataRow rawRow in raw.Rows)
            {
                DateTime date = Convert.ToDateTime(rawRow["date_added"]);
                bool special = CouponCalculations.ToBool(rawRow["special_return_open"]);
                DataRow row = view.NewRow();
                row["order_id"] = Convert.ToInt32(rawRow["order_id"]);
                row["bill_date"] = date.ToString("dd-MM-yyyy");
                row["days"] = SpecialCustomerRules.DaysSinceBill(date, DateTime.Now);
                row["grand_total"] = Convert.ToDecimal(rawRow["grand_total"]);
                row["window"] = SpecialCustomerRules.ReturnWindowLabel(date, DateTime.Now, special);
                row["remaining_qty"] = ToQty(rawRow["remaining_qty"]);
                row["customer_name"] = rawRow["customer_name"]?.ToString() ?? "";
                row["phone"] = rawRow["phone"]?.ToString() ?? "";
                row["note"] = rawRow["note"]?.ToString() ?? "";
                row["opened_by"] = FormatOpenedBy(rawRow);
                row["customer_id"] = Convert.ToInt32(rawRow["customer_id"]);
                view.Rows.Add(row);
            }

            return view;
        }

        static string FormatOpenedBy(DataRow rawRow)
        {
            string by = rawRow["opened_by"]?.ToString()?.Trim() ?? "";
            if (rawRow["special_return_at"] == DBNull.Value || rawRow["special_return_at"] == null)
                return by;

            string when = Convert.ToDateTime(rawRow["special_return_at"]).ToString("dd-MM-yyyy");
            return by.Length == 0 ? when : by + " · " + when;
        }

        int OrderIdForReturn()
        {
            int typed = ParseOrderId(txtReturnOrderId.Text);
            if (typed > 0)
                return typed;
            return SelectedOrderId();
        }

        static int ParseOrderId(string? text)
        {
            string digits = Digits(text ?? "");
            if (digits.Length == 0 || digits.Length > 9)
                return 0;
            return int.TryParse(digits, out int orderId) ? orderId : 0;
        }

        static decimal ReadManualRewardPercent(MySqlConnection conn, string phone)
        {
            using var cmd = Command(@"
                SELECT IFNULL(MAX(manual_reward_percent),0)
                FROM inv_customers
                WHERE phone=@phone OR TRIM(phone)=@phone", conn, null);
            cmd.Parameters.AddWithValue("@phone", phone);
            object result = cmd.ExecuteScalar();
            if (result == null || result == DBNull.Value)
                return 0;
            return Convert.ToDecimal(result);
        }

        void ShowOrders(DataTable view)
        {
            bindingOrders = true;
            dgvOrders.DataSource = view;
            bindingOrders = false;
        }

        void SelectOrder(int orderId)
        {
            foreach (DataGridViewRow row in dgvOrders.Rows)
            {
                if (row.IsNewRow)
                    continue;
                if (CellInt(row, "order_id") != orderId)
                    continue;
                row.Selected = true;
                if (row.Cells["order_id"].Visible)
                    dgvOrders.CurrentCell = row.Cells["order_id"];
                break;
            }
        }

        void ClearCustomer()
        {
            selectedCustomerId = 0;
            selectedPhone = "";
            selectedName = "";
            lblReward.Text = "Customer select karo.";
            dgvResets.DataSource = NewResetTable();
        }

        int SelectedCustomerId()
        {
            if (dgvCustomers.CurrentRow == null || dgvCustomers.CurrentRow.IsNewRow)
                return 0;
            return CellInt(dgvCustomers.CurrentRow, "id");
        }

        int SelectedOrderId()
        {
            if (dgvOrders.CurrentRow == null || dgvOrders.CurrentRow.IsNewRow)
                return 0;
            return CellInt(dgvOrders.CurrentRow, "order_id");
        }

        static int CellInt(DataGridViewRow row, string column)
        {
            object value = row.Cells[column].Value;
            return ToInt(value);
        }

        string DisplayName()
        {
            return selectedName.Length == 0 ? "Customer" : selectedName;
        }

        bool EnsureMaster()
        {
            if (IsMaster)
                return true;
            MessageBox.Show("Sirf Master Admin special customer change kar sakte hain.");
            return false;
        }

        void SetStatus(string text, Tone tone = Tone.Info)
        {
            lblStatus.Text = text;
            lblStatus.ForeColor = tone switch
            {
                Tone.Ok => Color.FromArgb(21, 128, 61),
                Tone.Error => Color.FromArgb(185, 28, 28),
                _ => Color.FromArgb(71, 85, 105)
            };
        }

        static void OrderGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (sender is not DataGridView grid || e.RowIndex < 0 || e.CellStyle == null)
                return;
            if (grid.Columns[e.ColumnIndex].Name != "window")
                return;

            string text = e.Value?.ToString() ?? "";
            if (text.Contains("special", StringComparison.OrdinalIgnoreCase))
                e.CellStyle.ForeColor = Color.FromArgb(180, 83, 9);
            else if (text == "Open")
                e.CellStyle.ForeColor = Color.FromArgb(21, 128, 61);
            else if (text == "Closed")
                e.CellStyle.ForeColor = Color.FromArgb(185, 28, 28);
        }

        static DataTable FillTable(
            MySqlConnection conn,
            string sql,
            MySqlTransaction? tx,
            params (string name, object value)[] args)
        {
            using var cmd = Command(sql, conn, tx);
            foreach ((string name, object value) in args)
                cmd.Parameters.AddWithValue(name, value);
            using var adapter = new MySqlDataAdapter(cmd);
            DataTable table = new DataTable();
            adapter.Fill(table);
            return table;
        }

        static MySqlCommand Command(string sql, MySqlConnection conn, MySqlTransaction? tx)
        {
            var cmd = new MySqlCommand(sql, conn);
            if (tx != null)
                cmd.Transaction = tx;
            return cmd;
        }

        static DataTable NewOrderTable()
        {
            DataTable table = new DataTable();
            table.Columns.Add("order_id", typeof(int));
            table.Columns.Add("bill_date", typeof(string));
            table.Columns.Add("days", typeof(int));
            table.Columns.Add("grand_total", typeof(decimal));
            table.Columns.Add("window", typeof(string));
            table.Columns.Add("remaining_qty", typeof(int));
            table.Columns.Add("customer_name", typeof(string));
            table.Columns.Add("phone", typeof(string));
            table.Columns.Add("note", typeof(string));
            table.Columns.Add("opened_by", typeof(string));
            table.Columns.Add("customer_id", typeof(int));
            return table;
        }

        static DataTable NewResetTable()
        {
            DataTable table = new DataTable();
            table.Columns.Add("when_text", typeof(string));
            table.Columns.Add("reward_percent", typeof(decimal));
            table.Columns.Add("cleared_amount", typeof(decimal));
            table.Columns.Add("previous_order_id", typeof(int));
            table.Columns.Add("reset_to_order_id", typeof(int));
            table.Columns.Add("note", typeof(string));
            table.Columns.Add("created_by", typeof(string));
            return table;
        }

        static DataGridViewTextBoxColumn Col(string name, string header, float weight, string? format = null)
        {
            var column = new DataGridViewTextBoxColumn
            {
                Name = name,
                DataPropertyName = name,
                HeaderText = header,
                FillWeight = weight,
                ReadOnly = true,
                MinimumWidth = 48
            };
            if (format != null)
                column.DefaultCellStyle.Format = format;
            return column;
        }

        static void StyleGrid(DataGridView grid)
        {
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.ReadOnly = true;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoGenerateColumns = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.RowHeadersVisible = false;
            grid.GridColor = Color.Gainsboro;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersHeight = 30;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            grid.DefaultCellStyle.Font = new Font("Segoe UI", 9f);
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(204, 251, 241);
            grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 23, 42);
        }

        static Button MakeButton(string text, int width, Color back, Color fore)
        {
            var button = new Button
            {
                Text = text,
                Width = width,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 8, 0)
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        static string NoteText(TextBox box)
        {
            string note = (box.Text ?? "").Trim();
            return note.Length > 200 ? note.Substring(0, 200) : note;
        }

        static string Actor()
        {
            string name = (LoginForm.LoggedInName ?? "").Trim();
            if (name.Length == 0)
                name = (LoginForm.LoggedInUser ?? "").Trim();
            if (name.Length == 0)
                name = "Master Admin";
            return name.Length > 100 ? name.Substring(0, 100) : name;
        }

        static bool IsAllDigits(string value)
        {
            if (value.Length == 0)
                return false;
            foreach (char ch in value)
            {
                if (!char.IsDigit(ch))
                    return false;
            }

            return true;
        }

        static string Digits(string value)
        {
            char[] chars = new char[value.Length];
            int count = 0;
            foreach (char ch in value)
            {
                if (char.IsDigit(ch))
                    chars[count++] = ch;
            }

            return new string(chars, 0, count);
        }

        static int ToInt(object? value)
        {
            if (value == null || value == DBNull.Value)
                return 0;
            return Convert.ToInt32(Convert.ToDecimal(value));
        }

        static int ToQty(object? value)
        {
            if (value == null || value == DBNull.Value)
                return 0;
            return Convert.ToInt32(Math.Truncate(Convert.ToDecimal(value)));
        }

        enum Tone
        {
            Info,
            Ok,
            Error
        }

        readonly struct RewardSnapshot
        {
            public RewardSnapshot(int lastOrderId, int latestOrderId, decimal pendingAmount)
            {
                LastOrderId = lastOrderId;
                LatestOrderId = latestOrderId;
                PendingAmount = pendingAmount;
            }

            public int LastOrderId { get; }
            public int LatestOrderId { get; }
            public decimal PendingAmount { get; }
        }
    }
}
