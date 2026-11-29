using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using MySql.Data.MySqlClient;

namespace BubbyPlanetShowroom
{
    public class DiscountManager : UserControl
    {
        readonly string currentRole;

        DataGridView dgvRules;
        Button btnNew;
        Button btnUpsert;
        Button btnDelete;
        Button btnRefresh;
        Label lblTitle;
        Label lblStatus;

        TextBox txtRuleName;
        ComboBox cmbCategory;
        ComboBox cmbSubCategory;
        ComboBox cmbGender;
        TextBox txtItemCode;
        NumericUpDown nudAgeMonths;
        NumericUpDown nudDiscountPercent;
        CheckBox chkActive;
        CheckBox chkStaffOnly;

        int editingRuleId = 0;

        DataTable? rulesTable;

        DataGridView dgvCoupons;
        Button btnCouponNew;
        Button btnCouponSave;
        Button btnCouponDelete;
        Button btnCouponRefresh;
        Label lblCouponStatus;
        TextBox txtCouponCode;
        TextBox txtCouponTitle;
        TextBox txtCouponMessage;
        DateTimePicker dtValidFrom;
        DateTimePicker dtValidTo;
        NumericUpDown nudCouponMinAmount;
        NumericUpDown nudCouponDiscountAmount;
        NumericUpDown nudCouponPercent;
        RadioButton rdoCouponFixed;
        RadioButton rdoCouponPercent;
        CheckBox chkCouponActive;
        RadioButton rdoCouponAll;
        RadioButton rdoCouponSpecial;
        int editingCouponId = 0;
        DataTable? couponsTable;
        Panel couponsPage = new Panel();
        NumericUpDown nudCouponUsesPerPhone;
        TopCustomersPage topCustomersPage;

        public DiscountManager(string role = "")
        {
            currentRole = (role ?? "").Trim();
            InitializeUI();
            this.Load += (s, e) =>
            {
                Reload();
                ReloadCoupons();
            };
        }

        private void InitializeUI()
        {
            this.Dock = DockStyle.Fill;
            this.BackColor = Color.White;

            TabControl tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Padding = new Point(8, 6),
                Font = new Font("Segoe UI", 9.5f)
            };
            TabPage rulesTab = new TabPage("Discount Rules");
            TabPage couponsTab = new TabPage("Coupons");
            TabPage topTab = new TabPage("Top Customers");
            Panel rulesPage = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            couponsPage = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            topCustomersPage = new TopCustomersPage { Dock = DockStyle.Fill };
            rulesTab.Controls.Add(rulesPage);
            couponsTab.Controls.Add(couponsPage);
            topTab.Controls.Add(topCustomersPage);

            TableLayoutPanel rulesRoot = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(0)
            };
            rulesRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            rulesRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            rulesRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            rulesRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 190F));
            rulesRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            rulesRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));

            lblTitle = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Padding = new Padding(12, 0, 0, 0),
                Text = "Discount Rules (Months-old items) — Master Admin only"
            };

            Panel topBar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 6) };

            btnNew = new Button { Text = "New", Width = 90, Dock = DockStyle.Left };
            btnUpsert = new Button { Text = "Add Rule", Width = 110, Dock = DockStyle.Left };
            btnDelete = new Button { Text = "Delete", Width = 90, Dock = DockStyle.Left };
            btnRefresh = new Button { Text = "Refresh", Width = 90, Dock = DockStyle.Left };

            btnNew.Click += (s, e) => ResetForm();
            btnUpsert.Click += (s, e) => UpsertRule();
            btnDelete.Click += (s, e) => DeleteSelected();
            btnRefresh.Click += (s, e) => Reload();

            topBar.Controls.Add(btnRefresh);
            topBar.Controls.Add(btnDelete);
            topBar.Controls.Add(btnUpsert);
            topBar.Controls.Add(btnNew);

            lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                ForeColor = Color.FromArgb(71, 85, 105),
                Text = ""
            };

            TableLayoutPanel formPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 8, 12, 8),
                BackColor = Color.White,
                ColumnCount = 4,
                RowCount = 5,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            formPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            formPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            formPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
            formPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            formPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F)); // rule name
            formPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F)); // category/sub
            formPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F)); // gender/minAge
            formPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F)); // itemcode/discount
            formPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F)); // active

            txtRuleName = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "e.g. 3 months old Toys 10%" };
            cmbCategory = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbSubCategory = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbGender = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            txtItemCode = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Optional: exact item_code" };
            nudAgeMonths = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 120, DecimalPlaces = 0, Value = 0 };
            nudDiscountPercent = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 100, DecimalPlaces = 2, Increment = 0.5m, Value = 0 };
            chkActive = new CheckBox { Dock = DockStyle.Bottom, Text = "Active", Checked = true, Height = 20 };
            chkStaffOnly = new CheckBox { Dock = DockStyle.Bottom, Text = "Staff only", Checked = false, Height = 20 };

            // Bind once (Reload() refreshes the list items but shouldn't multiply event handlers)
            cmbCategory.SelectedIndexChanged += (s, e) =>
            {
                cmbSubCategory.Items.Clear();
                LoadSubCategories();
            };

            formPanel.Controls.Add(new Label { Text = "Rule Name", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
            formPanel.Controls.Add(txtRuleName, 1, 0);
            formPanel.SetColumnSpan(txtRuleName, 3);

            formPanel.Controls.Add(new Label { Text = "Category", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
            formPanel.Controls.Add(cmbCategory, 1, 1);
            formPanel.Controls.Add(new Label { Text = "Sub Category", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 1);
            formPanel.Controls.Add(cmbSubCategory, 3, 1);

            formPanel.Controls.Add(new Label { Text = "Gender", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 2);
            formPanel.Controls.Add(cmbGender, 1, 2);
            formPanel.Controls.Add(new Label { Text = "Min Age (months)", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 2);
            formPanel.Controls.Add(nudAgeMonths, 3, 2);

            formPanel.Controls.Add(new Label { Text = "Item Code", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 3);
            formPanel.Controls.Add(txtItemCode, 1, 3);
            formPanel.Controls.Add(new Label { Text = "Discount %", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 3);
            formPanel.Controls.Add(nudDiscountPercent, 3, 3);

            formPanel.Controls.Add(chkActive, 1, 4);
            formPanel.Controls.Add(chkStaffOnly, 3, 4);

            dgvRules = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoGenerateColumns = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                RowHeadersVisible = false,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = Color.Gainsboro,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeight = 30,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EnableHeadersVisualStyles = false
            };

            dgvRules.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            dgvRules.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvRules.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);

            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", DataPropertyName = "id", HeaderText = "ID", ReadOnly = true, FillWeight = 8 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "rule_name", DataPropertyName = "rule_name", HeaderText = "Rule Name", FillWeight = 22 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "main_category", DataPropertyName = "main_category", HeaderText = "Category", FillWeight = 14 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "sub_category", DataPropertyName = "sub_category", HeaderText = "Sub", FillWeight = 12 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "gender", DataPropertyName = "gender", HeaderText = "Gender", FillWeight = 10 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "item_code", DataPropertyName = "item_code", HeaderText = "Item Code", FillWeight = 16 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "min_age_months", DataPropertyName = "min_age_months", HeaderText = "Months", FillWeight = 10 });
            dgvRules.Columns.Add(new DataGridViewTextBoxColumn { Name = "discount_percent", DataPropertyName = "discount_percent", HeaderText = "%", FillWeight = 8, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##" } });
            dgvRules.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "staff_only",
                DataPropertyName = "staff_only",
                HeaderText = "Staff",
                FillWeight = 8,
                TrueValue = true,
                FalseValue = false
            });
            dgvRules.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "is_active",
                DataPropertyName = "is_active",
                HeaderText = "Active",
                FillWeight = 8,
                TrueValue = true,
                FalseValue = false
            });
            dgvRules.DataError += (_, e) => e.ThrowException = false;

            dgvRules.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvRules.MultiSelect = false;
            dgvRules.ReadOnly = false;
            foreach (DataGridViewColumn c in dgvRules.Columns)
                c.ReadOnly = true;
            dgvRules.Columns["is_active"].ReadOnly = false;
            dgvRules.CellDoubleClick += (s, e) => LoadSelectedIntoForm();
            dgvRules.CellContentClick += (s, e) =>
            {
                if (e.RowIndex < 0)
                    return;
                if (dgvRules.Columns[e.ColumnIndex].Name == "is_active")
                {
                    // Commit checkbox edit first, so the Value reflects the user's click.
                    dgvRules.CommitEdit(DataGridViewDataErrorContexts.Commit);
                    dgvRules.EndEdit();
                    ToggleActiveFromGrid(e.RowIndex);
                }
            };

            Panel gridHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 0, 12, 4),
                BackColor = Color.White
            };
            gridHost.Controls.Add(dgvRules);

            rulesRoot.Controls.Add(lblTitle, 0, 0);
            rulesRoot.Controls.Add(topBar, 0, 1);
            rulesRoot.Controls.Add(formPanel, 0, 2);
            rulesRoot.Controls.Add(gridHost, 0, 3);
            rulesRoot.Controls.Add(lblStatus, 0, 4);
            rulesPage.Controls.Add(rulesRoot);

            BuildCouponsPage();
            tabs.TabPages.Add(rulesTab);
            tabs.TabPages.Add(couponsTab);
            tabs.TabPages.Add(topTab);
            tabs.SelectedIndexChanged += (_, _) =>
            {
                if (tabs.SelectedTab == couponsTab)
                    BeginInvoke(new Action(ReloadCoupons));
                else if (tabs.SelectedTab == topTab)
                    BeginInvoke(new Action(topCustomersPage.Reload));
            };
            this.Controls.Add(tabs);

            bool isMaster = string.Equals(currentRole, "Master Admin", StringComparison.OrdinalIgnoreCase);
            if (!isMaster)
            {
                lblTitle.Text = "Discount Rules (access denied: Master Admin only)";
                dgvRules.Enabled = false;
                btnNew.Enabled = false;
                btnUpsert.Enabled = false;
                btnDelete.Enabled = false;
                formPanel.Enabled = false;
                couponsPage.Enabled = false;
                topCustomersPage.Enabled = false;
            }
        }

        private static void NormalizeBoolColumn(DataTable table, string columnName)
        {
            if (!table.Columns.Contains(columnName))
                return;
            if (table.Columns[columnName].DataType == typeof(bool))
                return;

            bool[] values = new bool[table.Rows.Count];
            for (int i = 0; i < table.Rows.Count; i++)
                values[i] = CouponCalculations.ToBool(table.Rows[i][columnName]);

            int ordinal = table.Columns[columnName].Ordinal;
            table.Columns.Remove(columnName);
            DataColumn column = table.Columns.Add(columnName, typeof(bool));
            column.SetOrdinal(ordinal);
            for (int i = 0; i < table.Rows.Count; i++)
                table.Rows[i][columnName] = values[i];
        }

        private void Reload()
        {
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureAgeDiscountSchema(conn);

                // Rebuild categories each time (so new categories appear too)
                cmbCategory.Items.Clear();
                cmbSubCategory.Items.Clear();
                cmbGender.Items.Clear();
                LoadCategories(conn);
                LoadSubCategories();
                LoadGenders(conn);

                using var da = new MySqlDataAdapter(
                    "SELECT id, rule_name, main_category, sub_category, gender, item_code, min_age_months, discount_percent, staff_only, is_active FROM inv_age_discount_rules ORDER BY is_active DESC, staff_only DESC, min_age_months DESC, rule_name",
                    conn
                );

                rulesTable = new DataTable();
                da.Fill(rulesTable);

                if (!rulesTable.Columns.Contains("is_active"))
                    rulesTable.Columns.Add("is_active", typeof(bool));
                if (!rulesTable.Columns.Contains("staff_only"))
                    rulesTable.Columns.Add("staff_only", typeof(bool));
                NormalizeBoolColumn(rulesTable, "is_active");
                NormalizeBoolColumn(rulesTable, "staff_only");

                dgvRules.DataSource = null;
                dgvRules.DataSource = rulesTable;
                dgvRules.ClearSelection();
                dgvRules.Refresh();
                lblStatus.Text = $"Loaded rules: {rulesTable.Rows.Count}";
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Load failed.";
                MessageBox.Show("Failed to load discount rules.\n" + ex.Message);
            }
        }

        private void LoadCategories(MySqlConnection conn)
        {
            if (cmbCategory.Items.Count > 0)
                return;

            cmbCategory.Items.Clear();
            cmbCategory.Items.Add("All");

            try
            {
                using var cmd = new MySqlCommand("SELECT DISTINCT main_category FROM inv_items_master WHERE IFNULL(main_category,'')<>'' ORDER BY main_category", conn);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string cat = reader[0]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(cat))
                        cmbCategory.Items.Add(cat.Trim());
                }
            }
            catch
            {
                // categories optional
            }

            cmbCategory.SelectedIndex = 0;
        }

        private void LoadSubCategories()
        {
            cmbSubCategory.Items.Clear();
            cmbSubCategory.Items.Add("All");

            try
            {
                string category = (cmbCategory.SelectedItem?.ToString() ?? "All").Trim();
                using var conn = DB.GetConnection();
                conn.Open();

                string sql = "SELECT DISTINCT sub_category FROM inv_items_master WHERE IFNULL(sub_category,'')<>''";
                if (!string.Equals(category, "All", StringComparison.OrdinalIgnoreCase))
                    sql += " AND main_category=@cat";
                sql += " ORDER BY sub_category";

                using var cmd = new MySqlCommand(sql, conn);
                if (!string.Equals(category, "All", StringComparison.OrdinalIgnoreCase))
                    cmd.Parameters.AddWithValue("@cat", category);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string sub = reader[0]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(sub))
                        cmbSubCategory.Items.Add(sub.Trim());
                }
            }
            catch { }

            cmbSubCategory.SelectedIndex = 0;
        }

        private void LoadGenders(MySqlConnection conn)
        {
            cmbGender.Items.Clear();
            cmbGender.Items.Add("All");

            try
            {
                using var cmd = new MySqlCommand("SELECT DISTINCT gender FROM inv_items_master WHERE IFNULL(gender,'')<>'' ORDER BY gender", conn);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string g = reader[0]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(g))
                        cmbGender.Items.Add(g.Trim());
                }
            }
            catch { }

            cmbGender.SelectedIndex = 0;
        }

        private void ResetForm()
        {
            editingRuleId = 0;
            txtRuleName.Text = "";
            if (cmbCategory.Items.Count == 0)
                cmbCategory.Items.Add("All");
            cmbCategory.SelectedIndex = 0;
            if (cmbSubCategory.Items.Count == 0)
                cmbSubCategory.Items.Add("All");
            cmbSubCategory.SelectedIndex = 0;
            if (cmbGender.Items.Count == 0)
                cmbGender.Items.Add("All");
            cmbGender.SelectedIndex = 0;
            txtItemCode.Text = "";
            nudAgeMonths.Value = 0;
            nudDiscountPercent.Value = 0;
            chkActive.Checked = true;
            chkStaffOnly.Checked = false;
            btnUpsert.Text = "Add Rule";
            if (rulesTable == null)
                lblStatus.Text = "New rule.";
            else
                lblStatus.Text = $"Loaded rules: {rulesTable.Rows.Count}";
        }

        private void LoadSelectedIntoForm()
        {
            if (dgvRules.CurrentRow == null)
                return;

            object idObj = dgvRules.CurrentRow.Cells["id"]?.Value ?? "";
            if (!int.TryParse(idObj.ToString(), out int id) || id <= 0)
                return;

            editingRuleId = id;
            txtRuleName.Text = dgvRules.CurrentRow.Cells["rule_name"]?.Value?.ToString() ?? "";

            string cat = dgvRules.CurrentRow.Cells["main_category"]?.Value?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(cat))
            {
                cmbCategory.SelectedIndex = 0;
            }
            else
            {
                int idx = cmbCategory.FindStringExact(cat);
                cmbCategory.SelectedIndex = idx >= 0 ? idx : 0;
            }

            string sub = dgvRules.CurrentRow.Cells["sub_category"]?.Value?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(sub))
            {
                cmbSubCategory.SelectedIndex = 0;
            }
            else
            {
                int sidx = cmbSubCategory.FindStringExact(sub);
                cmbSubCategory.SelectedIndex = sidx >= 0 ? sidx : 0;
            }

            string gen = dgvRules.CurrentRow.Cells["gender"]?.Value?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(gen))
            {
                cmbGender.SelectedIndex = 0;
            }
            else
            {
                int gidx = cmbGender.FindStringExact(gen);
                cmbGender.SelectedIndex = gidx >= 0 ? gidx : 0;
            }

            txtItemCode.Text = dgvRules.CurrentRow.Cells["item_code"]?.Value?.ToString() ?? "";

            if (int.TryParse(dgvRules.CurrentRow.Cells["min_age_months"]?.Value?.ToString(), out int m))
                nudAgeMonths.Value = Math.Min(nudAgeMonths.Maximum, Math.Max(nudAgeMonths.Minimum, m));

            if (decimal.TryParse(dgvRules.CurrentRow.Cells["discount_percent"]?.Value?.ToString(), out decimal d))
                nudDiscountPercent.Value = Math.Min(nudDiscountPercent.Maximum, Math.Max(nudDiscountPercent.Minimum, d));

            bool active = false;
            object aObj = dgvRules.CurrentRow.Cells["is_active"]?.Value ?? 0;
            if (aObj is bool b)
                active = b;
            else
                active = aObj.ToString() == "1";
            chkActive.Checked = active;

            bool staffOnly = false;
            object staffObj = dgvRules.CurrentRow.Cells["staff_only"]?.Value ?? 0;
            if (staffObj is bool sb)
                staffOnly = sb;
            else
                staffOnly = staffObj.ToString() == "1";
            chkStaffOnly.Checked = staffOnly;

            btnUpsert.Text = "Update Rule";
            lblStatus.Text = $"Editing rule #{editingRuleId} (double-click row to edit).";
        }

        private void UpsertRule()
        {
            string ruleName = (txtRuleName.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(ruleName))
            {
                MessageBox.Show("Rule name required.");
                txtRuleName.Focus();
                return;
            }

            string category = (cmbCategory.SelectedItem?.ToString() ?? "All").Trim();
            if (string.Equals(category, "All", StringComparison.OrdinalIgnoreCase))
                category = "";

            string subCategory = (cmbSubCategory.SelectedItem?.ToString() ?? "All").Trim();
            if (string.Equals(subCategory, "All", StringComparison.OrdinalIgnoreCase))
                subCategory = "";

            string gender = (cmbGender.SelectedItem?.ToString() ?? "All").Trim();
            if (string.Equals(gender, "All", StringComparison.OrdinalIgnoreCase))
                gender = "";

            string itemCode = (txtItemCode.Text ?? "").Trim();
            int ageMonths = (int)nudAgeMonths.Value;
            decimal discountPercent = nudDiscountPercent.Value;
            int isActive = chkActive.Checked ? 1 : 0;
            int staffOnly = chkStaffOnly.Checked ? 1 : 0;

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureAgeDiscountSchema(conn);

                if (editingRuleId <= 0)
                {
                    using var cmd = new MySqlCommand(@"
INSERT INTO inv_age_discount_rules
(rule_name, main_category, sub_category, gender, item_code, min_age_months, discount_percent, staff_only, is_active)
VALUES
(@name, @cat, @sub, @gender, @code, @age, @disc, @staffOnly, @active);", conn);

                    cmd.Parameters.AddWithValue("@name", ruleName);
                    cmd.Parameters.AddWithValue("@cat", string.IsNullOrWhiteSpace(category) ? DBNull.Value : category);
                    cmd.Parameters.AddWithValue("@sub", string.IsNullOrWhiteSpace(subCategory) ? DBNull.Value : subCategory);
                    cmd.Parameters.AddWithValue("@gender", string.IsNullOrWhiteSpace(gender) ? DBNull.Value : gender);
                    cmd.Parameters.AddWithValue("@code", string.IsNullOrWhiteSpace(itemCode) ? DBNull.Value : itemCode);
                    cmd.Parameters.AddWithValue("@age", ageMonths);
                    cmd.Parameters.AddWithValue("@disc", discountPercent);
                    cmd.Parameters.AddWithValue("@staffOnly", staffOnly);
                    cmd.Parameters.AddWithValue("@active", isActive);
                    cmd.ExecuteNonQuery();

                    lblStatus.Text = "Rule added.";
                }
                else
                {
                    using var cmd = new MySqlCommand(@"
UPDATE inv_age_discount_rules SET
    rule_name=@name,
    main_category=@cat,
    sub_category=@sub,
    gender=@gender,
    item_code=@code,
    min_age_months=@age,
    discount_percent=@disc,
    staff_only=@staffOnly,
    is_active=@active
WHERE id=@id;", conn);

                    cmd.Parameters.AddWithValue("@id", editingRuleId);
                    cmd.Parameters.AddWithValue("@name", ruleName);
                    cmd.Parameters.AddWithValue("@cat", string.IsNullOrWhiteSpace(category) ? DBNull.Value : category);
                    cmd.Parameters.AddWithValue("@sub", string.IsNullOrWhiteSpace(subCategory) ? DBNull.Value : subCategory);
                    cmd.Parameters.AddWithValue("@gender", string.IsNullOrWhiteSpace(gender) ? DBNull.Value : gender);
                    cmd.Parameters.AddWithValue("@code", string.IsNullOrWhiteSpace(itemCode) ? DBNull.Value : itemCode);
                    cmd.Parameters.AddWithValue("@age", ageMonths);
                    cmd.Parameters.AddWithValue("@disc", discountPercent);
                    cmd.Parameters.AddWithValue("@staffOnly", staffOnly);
                    cmd.Parameters.AddWithValue("@active", isActive);
                    cmd.ExecuteNonQuery();

                    lblStatus.Text = $"Rule #{editingRuleId} updated.";
                }

                Reload();
                ResetForm();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to save rule.\n" + ex.Message);
            }
        }

        private void DeleteSelected()
        {
            if (dgvRules.CurrentRow == null)
                return;

            object idObj = dgvRules.CurrentRow.Cells["id"]?.Value ?? "";
            if (!int.TryParse(idObj.ToString(), out int id) || id <= 0)
            {
                dgvRules.Rows.Remove(dgvRules.CurrentRow);
                return;
            }

            if (MessageBox.Show("Delete selected rule?", "Confirm", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureAgeDiscountSchema(conn);

                using var cmd = new MySqlCommand("DELETE FROM inv_age_discount_rules WHERE id=@id", conn);
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();

                Reload();
                if (editingRuleId == id)
                    ResetForm();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to delete rule.\n" + ex.Message);
            }
        }

        private void ToggleActiveFromGrid(int rowIndex)
        {
            try
            {
                if (dgvRules.Rows.Count <= rowIndex)
                    return;

                object idObj = dgvRules.Rows[rowIndex].Cells["id"]?.Value ?? "";
                if (!int.TryParse(idObj.ToString(), out int id) || id <= 0)
                    return;

                object activeObj = dgvRules.Rows[rowIndex].Cells["is_active"]?.Value ?? 0;
                int activeInt;
                if (activeObj is bool b)
                    activeInt = b ? 1 : 0;
                else
                    activeInt = activeObj.ToString() == "1" ? 1 : 0;

                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureAgeDiscountSchema(conn);

                using var cmd = new MySqlCommand("UPDATE inv_age_discount_rules SET is_active=@a WHERE id=@id", conn);
                cmd.Parameters.AddWithValue("@id", id);
                cmd.Parameters.AddWithValue("@a", activeInt);
                cmd.ExecuteNonQuery();

                lblStatus.Text = $"Rule #{id} active = {activeInt}";
                Reload();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update Active flag.\n" + ex.Message);
            }
        }

        private void BuildCouponsPage()
        {
            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(0)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 444F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));

            Label title = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Padding = new Padding(12, 0, 0, 0),
                Text = "Coupons — fixed discount with a minimum purchase, or percent off with no minimum"
            };

            Panel topBar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 6) };
            btnCouponNew = new Button { Text = "New", Width = 90, Dock = DockStyle.Left };
            btnCouponSave = new Button { Text = "Add Coupon", Width = 120, Dock = DockStyle.Left };
            btnCouponDelete = new Button { Text = "Delete", Width = 90, Dock = DockStyle.Left };
            btnCouponRefresh = new Button { Text = "Refresh", Width = 90, Dock = DockStyle.Left };
            btnCouponNew.Click += (_, _) => ResetCouponForm();
            btnCouponSave.Click += (_, _) => UpsertCoupon();
            btnCouponDelete.Click += (_, _) => DeleteSelectedCoupon();
            btnCouponRefresh.Click += (_, _) => ReloadCoupons();
            topBar.Controls.Add(btnCouponRefresh);
            topBar.Controls.Add(btnCouponDelete);
            topBar.Controls.Add(btnCouponSave);
            topBar.Controls.Add(btnCouponNew);

            TableLayoutPanel form = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 8, 12, 8),
                BackColor = Color.White,
                ColumnCount = 4,
                RowCount = 8
            };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100F));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 168F));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));

            txtCouponCode = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "e.g. BUBBY10" };
            txtCouponTitle = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "e.g. Instagram 10% festive offer" };
            txtCouponMessage = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                MaxLength = 1000,
                PlaceholderText = "This message is sent to every mobile assigned to this coupon"
            };
            dtValidFrom = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "dd-MM-yyyy",
                Value = DateTime.Today
            };
            dtValidTo = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "dd-MM-yyyy",
                Value = DateTime.Today
            };
            nudCouponMinAmount = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 9999999,
                DecimalPlaces = 2,
                Increment = 50,
                ThousandsSeparator = true,
                Value = 0
            };
            nudCouponDiscountAmount = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 9999999,
                DecimalPlaces = 2,
                Increment = 10,
                ThousandsSeparator = true,
                Value = 0
            };
            nudCouponPercent = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 100,
                DecimalPlaces = 2,
                Increment = 1,
                Value = 0
            };
            rdoCouponFixed = new RadioButton
            {
                Text = "Fixed discount, minimum purchase",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(0, 6, 18, 0)
            };
            rdoCouponPercent = new RadioButton
            {
                Text = "Percent off, no minimum",
                AutoSize = true,
                Margin = new Padding(0, 6, 0, 0)
            };
            rdoCouponFixed.CheckedChanged += (_, _) => ApplyCouponKind();
            var kind = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            kind.Controls.Add(rdoCouponFixed);
            kind.Controls.Add(rdoCouponPercent);
            dtValidFrom.ValueChanged += (_, _) =>
            {
                if (dtValidTo.Value.Date < dtValidFrom.Value.Date)
                    dtValidTo.Value = dtValidFrom.Value.Date;
            };
            nudCouponUsesPerPhone = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 1,
                Maximum = 99,
                DecimalPlaces = 0,
                Value = 1
            };
            chkCouponActive = new CheckBox { Text = "Active", Checked = true, AutoSize = true, Dock = DockStyle.Left };
            rdoCouponAll = new RadioButton
            {
                Text = "All customers (new and old)",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(0, 6, 18, 0)
            };
            rdoCouponSpecial = new RadioButton
            {
                Text = "Special customers only",
                AutoSize = true,
                Margin = new Padding(0, 6, 0, 0)
            };
            rdoCouponAll.CheckedChanged += (_, _) => ApplyCouponAudience();
            var who = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            who.Controls.Add(rdoCouponAll);
            who.Controls.Add(rdoCouponSpecial);

            form.Controls.Add(new Label { Text = "For", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
            form.Controls.Add(who, 1, 0);
            form.SetColumnSpan(who, 3);
            form.Controls.Add(new Label { Text = "Code", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
            form.Controls.Add(txtCouponCode, 1, 1);
            form.Controls.Add(new Label { Text = "Title", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 1);
            form.Controls.Add(txtCouponTitle, 3, 1);
            form.Controls.Add(new Label { Text = "Valid From", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 2);
            form.Controls.Add(dtValidFrom, 1, 2);
            form.Controls.Add(new Label { Text = "Valid To", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 2);
            form.Controls.Add(dtValidTo, 3, 2);
            form.Controls.Add(new Label { Text = "Kind", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 3);
            form.Controls.Add(kind, 1, 3);
            form.SetColumnSpan(kind, 3);
            form.Controls.Add(new Label { Text = "Min Amount", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 4);
            form.Controls.Add(nudCouponMinAmount, 1, 4);
            form.Controls.Add(new Label { Text = "Discount ₹", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 4);
            form.Controls.Add(nudCouponDiscountAmount, 3, 4);
            form.Controls.Add(new Label { Text = "Discount %", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 5);
            form.Controls.Add(nudCouponPercent, 1, 5);
            form.Controls.Add(new Label { Text = "Uses / phone", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 5);
            form.Controls.Add(nudCouponUsesPerPhone, 3, 5);
            form.Controls.Add(new Label { Text = "Message", TextAlign = ContentAlignment.TopLeft, Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) }, 0, 6);
            form.Controls.Add(txtCouponMessage, 1, 6);
            form.SetColumnSpan(txtCouponMessage, 3);
            form.Controls.Add(chkCouponActive, 1, 7);
            Button btnSaveInline = new Button { Text = "Save Coupon", Dock = DockStyle.Fill };
            btnSaveInline.Click += (_, _) => UpsertCoupon();
            form.Controls.Add(btnSaveInline, 3, 7);
            ApplyCouponAudience();
            ApplyCouponKind();

            dgvCoupons = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoGenerateColumns = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                RowHeadersVisible = false,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = Color.Gainsboro,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeight = 32,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EnableHeadersVisualStyles = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                ReadOnly = true,
                Visible = true
            };
            dgvCoupons.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            dgvCoupons.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvCoupons.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", DataPropertyName = "id", HeaderText = "ID", FillWeight = 8 });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "coupon_code", DataPropertyName = "coupon_code", HeaderText = "Code", FillWeight = 16 });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "title", DataPropertyName = "title", HeaderText = "Title", FillWeight = 16 });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "offer_message", DataPropertyName = "offer_message", HeaderText = "Message", FillWeight = 22 });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "audience", DataPropertyName = "audience", HeaderText = "For", FillWeight = 16 });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "min_purchase_amount",
                DataPropertyName = "min_purchase_amount",
                HeaderText = "Min Amount",
                FillWeight = 12,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "0.00" }
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "discount_amount",
                DataPropertyName = "discount_amount",
                HeaderText = "Discount ₹",
                FillWeight = 12,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "0.00" }
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "discount_type",
                DataPropertyName = "kind",
                HeaderText = "Kind",
                FillWeight = 14
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "discount_percent",
                DataPropertyName = "discount_percent",
                HeaderText = "Discount %",
                FillWeight = 12,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##" }
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "uses_per_phone",
                DataPropertyName = "uses_per_phone",
                HeaderText = "Uses / phone",
                FillWeight = 12
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "valid_from",
                DataPropertyName = "valid_from",
                HeaderText = "Valid From",
                FillWeight = 14,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "dd-MMM-yyyy" }
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "valid_to",
                DataPropertyName = "valid_to",
                HeaderText = "Valid To",
                FillWeight = 14,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "dd-MMM-yyyy" }
            });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "status", DataPropertyName = "status", HeaderText = "Status", FillWeight = 12 });
            dgvCoupons.Columns.Add(new DataGridViewTextBoxColumn { Name = "is_active", DataPropertyName = "active_text", HeaderText = "Active", FillWeight = 8 });
            dgvCoupons.DataError += (_, e) => e.ThrowException = false;
            dgvCoupons.CellDoubleClick += (_, _) => LoadSelectedCouponIntoForm();

            lblCouponStatus = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                ForeColor = Color.FromArgb(71, 85, 105),
                Text = "All customers: any mobile, limited by Uses / phone. Special customers: only mobiles you assign on Top Customers."
            };

            root.Controls.Add(title, 0, 0);
            root.Controls.Add(topBar, 0, 1);
            root.Controls.Add(form, 0, 2);
            root.Controls.Add(dgvCoupons, 0, 3);
            root.Controls.Add(lblCouponStatus, 0, 4);

            couponsPage.Controls.Clear();
            couponsPage.Controls.Add(root);
        }

        private void ReloadCoupons()
        {
            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);

                using var da = new MySqlDataAdapter(
                    @"SELECT id, coupon_code, title, offer_message, min_purchase_amount, discount_amount, discount_type, discount_percent, uses_per_phone, valid_from, valid_to, is_active, for_special,
(SELECT COUNT(*) FROM inv_coupon_phones p WHERE p.coupon_id = inv_coupons.id) AS assigned_phones
FROM inv_coupons
ORDER BY is_active DESC, valid_to DESC, coupon_code",
                    conn);

                couponsTable = new DataTable();
                da.Fill(couponsTable);
                if (!couponsTable.Columns.Contains("status"))
                    couponsTable.Columns.Add("status", typeof(string));
                if (!couponsTable.Columns.Contains("active_text"))
                    couponsTable.Columns.Add("active_text", typeof(string));
                if (!couponsTable.Columns.Contains("audience"))
                    couponsTable.Columns.Add("audience", typeof(string));
                if (!couponsTable.Columns.Contains("kind"))
                    couponsTable.Columns.Add("kind", typeof(string));

                DateTime today = DateTime.Today;
                foreach (DataRow row in couponsTable.Rows)
                {
                    DateTime from = CouponCalculations.ToDate(row["valid_from"]);
                    DateTime to = CouponCalculations.ToDate(row["valid_to"]);
                    bool active = CouponCalculations.ToBool(row["is_active"]);
                    row["status"] = CouponCalculations.StatusOn(today, from, to, active);
                    row["active_text"] = active ? "Yes" : "No";
                    int assigned = Convert.ToInt32(row["assigned_phones"]);
                    bool special = CouponCalculations.ToBool(row["for_special"]) || assigned > 0;
                    row["audience"] = special ? "Special" : "All customers";
                    bool percent = string.Equals(row["discount_type"]?.ToString(), "percent", StringComparison.OrdinalIgnoreCase);
                    row["kind"] = percent ? "Percent" : "Fixed";
                }

                dgvCoupons.DataSource = null;
                dgvCoupons.DataSource = couponsTable;
                dgvCoupons.ClearSelection();
                dgvCoupons.Refresh();
                lblCouponStatus.Text = $"Loaded coupons: {couponsTable.Rows.Count}";
            }
            catch (Exception ex)
            {
                lblCouponStatus.Text = "Load failed.";
                MessageBox.Show("Failed to load coupons.\n" + ex.Message);
            }
        }

        private void ResetCouponForm()
        {
            editingCouponId = 0;
            txtCouponCode.Text = "";
            txtCouponTitle.Text = "";
            txtCouponMessage.Text = "";
            dtValidFrom.Value = DateTime.Today;
            dtValidTo.Value = DateTime.Today;
            nudCouponMinAmount.Value = 0;
            nudCouponDiscountAmount.Value = 0;
            nudCouponPercent.Value = 0;
            nudCouponUsesPerPhone.Value = 1;
            chkCouponActive.Checked = true;
            rdoCouponAll.Checked = true;
            rdoCouponFixed.Checked = true;
            ApplyCouponAudience();
            ApplyCouponKind();
            btnCouponSave.Text = "Add Coupon";
            lblCouponStatus.Text = couponsTable == null
                ? "New coupon."
                : $"Loaded coupons: {couponsTable.Rows.Count}";
        }

        private void LoadSelectedCouponIntoForm()
        {
            if (dgvCoupons.CurrentRow == null)
                return;

            object idObj = dgvCoupons.CurrentRow.Cells["id"]?.Value ?? "";
            if (!int.TryParse(idObj.ToString(), out int id) || id <= 0)
                return;

            editingCouponId = id;
            txtCouponCode.Text = dgvCoupons.CurrentRow.Cells["coupon_code"]?.Value?.ToString() ?? "";
            txtCouponTitle.Text = dgvCoupons.CurrentRow.Cells["title"]?.Value?.ToString() ?? "";
            txtCouponMessage.Text = dgvCoupons.CurrentRow.Cells["offer_message"]?.Value?.ToString() ?? "";
            decimal minAmount = CouponCalculations.ToAmount(dgvCoupons.CurrentRow.Cells["min_purchase_amount"]?.Value);
            decimal discountAmount = CouponCalculations.ToAmount(dgvCoupons.CurrentRow.Cells["discount_amount"]?.Value);
            decimal discountPercent = CouponCalculations.ToAmount(dgvCoupons.CurrentRow.Cells["discount_percent"]?.Value);
            string kind = dgvCoupons.CurrentRow.Cells["discount_type"]?.Value?.ToString() ?? "";
            bool percent = string.Equals(kind, "Percent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, "percent", StringComparison.OrdinalIgnoreCase);
            if (percent)
                rdoCouponPercent.Checked = true;
            else
                rdoCouponFixed.Checked = true;
            ApplyCouponKind();
            if (percent)
            {
                nudCouponPercent.Value = Math.Min(nudCouponPercent.Maximum, Math.Max(nudCouponPercent.Minimum, discountPercent));
            }
            else
            {
                nudCouponMinAmount.Value = Math.Min(nudCouponMinAmount.Maximum, Math.Max(nudCouponMinAmount.Minimum, minAmount));
                nudCouponDiscountAmount.Value = Math.Min(nudCouponDiscountAmount.Maximum, Math.Max(nudCouponDiscountAmount.Minimum, discountAmount));
            }
            int usesPerPhone = (int)CouponCalculations.ToAmount(dgvCoupons.CurrentRow.Cells["uses_per_phone"]?.Value);
            if (usesPerPhone < 1)
                usesPerPhone = 1;
            nudCouponUsesPerPhone.Value = Math.Min(nudCouponUsesPerPhone.Maximum, usesPerPhone);

            DateTime from = CouponCalculations.ToDate(dgvCoupons.CurrentRow.Cells["valid_from"]?.Value);
            DateTime to = CouponCalculations.ToDate(dgvCoupons.CurrentRow.Cells["valid_to"]?.Value);
            if (from > DateTime.MinValue)
                dtValidFrom.Value = from;
            if (to > DateTime.MinValue)
                dtValidTo.Value = to;

            object activeObj = dgvCoupons.CurrentRow.Cells["is_active"]?.Value
                ?? dgvCoupons.CurrentRow.Cells["active_text"]?.Value
                ?? 0;
            chkCouponActive.Checked = CouponCalculations.ToBool(activeObj)
                || string.Equals(activeObj?.ToString(), "Yes", StringComparison.OrdinalIgnoreCase);

            string audience = dgvCoupons.CurrentRow.Cells["audience"]?.Value?.ToString() ?? "";
            if (string.Equals(audience, "Special", StringComparison.OrdinalIgnoreCase))
                rdoCouponSpecial.Checked = true;
            else
                rdoCouponAll.Checked = true;
            ApplyCouponAudience();

            btnCouponSave.Text = "Update Coupon";
            lblCouponStatus.Text = rdoCouponSpecial.Checked
                ? $"Editing special coupon #{editingCouponId}. Assign mobiles on Top Customers."
                : $"Editing common coupon #{editingCouponId}. Mobile is required. Uses / phone limits each number.";
        }

        private void ApplyCouponAudience()
        {
            nudCouponUsesPerPhone.Enabled = true;
        }

        private void ApplyCouponKind()
        {
            bool percent = rdoCouponPercent.Checked;
            nudCouponMinAmount.Enabled = !percent;
            nudCouponDiscountAmount.Enabled = !percent;
            nudCouponPercent.Enabled = percent;
            if (percent)
            {
                nudCouponMinAmount.Value = 0;
                nudCouponDiscountAmount.Value = 0;
            }
            else
            {
                nudCouponPercent.Value = 0;
            }
        }

        private void UpsertCoupon()
        {
            string code = CouponCalculations.NormalizeCode(txtCouponCode.Text);
            string title = (txtCouponTitle.Text ?? "").Trim();
            string offerMessage = (txtCouponMessage.Text ?? "").Trim();
            DateTime validFrom = dtValidFrom.Value.Date;
            DateTime validTo = dtValidTo.Value.Date;
            bool percentOffer = rdoCouponPercent.Checked;
            decimal minAmount = percentOffer ? 0m : nudCouponMinAmount.Value;
            decimal discountAmount = percentOffer ? 0m : nudCouponDiscountAmount.Value;
            decimal discountPercent = percentOffer ? nudCouponPercent.Value : 0m;
            bool special = rdoCouponSpecial.Checked;
            int usesPerPhone = (int)nudCouponUsesPerPhone.Value;
            int isActive = chkCouponActive.Checked ? 1 : 0;

            if (string.IsNullOrWhiteSpace(code))
            {
                MessageBox.Show("Coupon code required.");
                txtCouponCode.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                MessageBox.Show("Coupon title required.");
                txtCouponTitle.Focus();
                return;
            }

            if (!CouponCalculations.IsDateRangeValid(validFrom, validTo))
            {
                MessageBox.Show("Valid To date must be on or after Valid From.");
                dtValidTo.Focus();
                return;
            }

            if (percentOffer)
            {
                if (discountPercent <= 0m)
                {
                    MessageBox.Show("Enter the percent off, for example 20. This coupon has no minimum purchase.");
                    nudCouponPercent.Focus();
                    return;
                }
            }
            else
            {
                if (minAmount <= 0m)
                {
                    MessageBox.Show("Fixed discount needs a minimum purchase, for example 1000.");
                    nudCouponMinAmount.Focus();
                    return;
                }

                if (discountAmount <= 0m)
                {
                    MessageBox.Show("Enter the fixed discount, for example 100.");
                    nudCouponDiscountAmount.Focus();
                    return;
                }
            }

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);

                if (editingCouponId <= 0)
                {
                    using var cmd = new MySqlCommand(@"
INSERT INTO inv_coupons (coupon_code, title, offer_message, valid_from, valid_to, min_purchase_amount, discount_amount, discount_type, discount_percent, uses_per_phone, is_active, for_special)
VALUES (@code, @title, @message, @validFrom, @validTo, @minAmount, @discountAmount, @discountType, @discountPercent, @uses, @active, @special);", conn);
                    cmd.Parameters.AddWithValue("@code", code);
                    cmd.Parameters.AddWithValue("@title", title);
                    cmd.Parameters.AddWithValue("@message", offerMessage);
                    cmd.Parameters.Add("@validFrom", MySqlDbType.Date).Value = validFrom.Date;
                    cmd.Parameters.Add("@validTo", MySqlDbType.Date).Value = validTo.Date;
                    cmd.Parameters.AddWithValue("@minAmount", minAmount);
                    cmd.Parameters.AddWithValue("@discountAmount", discountAmount);
                    cmd.Parameters.AddWithValue("@discountType", percentOffer ? "percent" : "fixed");
                    cmd.Parameters.AddWithValue("@discountPercent", discountPercent);
                    cmd.Parameters.AddWithValue("@uses", usesPerPhone);
                    cmd.Parameters.AddWithValue("@active", isActive);
                    cmd.Parameters.AddWithValue("@special", special ? 1 : 0);
                    cmd.ExecuteNonQuery();
                }
                else
                {
                    using var cmd = new MySqlCommand(@"
UPDATE inv_coupons SET
    coupon_code=@code,
    title=@title,
    offer_message=@message,
    valid_from=@validFrom,
    valid_to=@validTo,
    min_purchase_amount=@minAmount,
    discount_amount=@discountAmount,
    discount_type=@discountType,
    discount_percent=@discountPercent,
    uses_per_phone=@uses,
    is_active=@active,
    for_special=@special
WHERE id=@id;", conn);
                    cmd.Parameters.AddWithValue("@id", editingCouponId);
                    cmd.Parameters.AddWithValue("@code", code);
                    cmd.Parameters.AddWithValue("@title", title);
                    cmd.Parameters.AddWithValue("@message", offerMessage);
                    cmd.Parameters.Add("@validFrom", MySqlDbType.Date).Value = validFrom.Date;
                    cmd.Parameters.Add("@validTo", MySqlDbType.Date).Value = validTo.Date;
                    cmd.Parameters.AddWithValue("@minAmount", minAmount);
                    cmd.Parameters.AddWithValue("@discountAmount", discountAmount);
                    cmd.Parameters.AddWithValue("@discountType", percentOffer ? "percent" : "fixed");
                    cmd.Parameters.AddWithValue("@discountPercent", discountPercent);
                    cmd.Parameters.AddWithValue("@uses", usesPerPhone);
                    cmd.Parameters.AddWithValue("@active", isActive);
                    cmd.Parameters.AddWithValue("@special", special ? 1 : 0);
                    cmd.ExecuteNonQuery();
                    if (!special)
                    {
                        using var clear = new MySqlCommand("DELETE FROM inv_coupon_phones WHERE coupon_id=@id", conn);
                        clear.Parameters.AddWithValue("@id", editingCouponId);
                        clear.ExecuteNonQuery();
                    }
                }

                ReloadCoupons();
                ResetCouponForm();
                lblCouponStatus.Text = special
                    ? "Special coupon saved. Open Top Customers, choose the ranks, and press Assign these."
                    : "Common coupon saved. Any new or old customer can use it after entering their mobile. Uses / phone limits that number.";
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                MessageBox.Show("This coupon code already exists. Use a different code.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to save coupon.\n" + ex.Message);
            }
        }

        private void DeleteSelectedCoupon()
        {
            if (dgvCoupons.CurrentRow == null)
                return;

            object idObj = dgvCoupons.CurrentRow.Cells["id"]?.Value ?? "";
            if (!int.TryParse(idObj.ToString(), out int id) || id <= 0)
                return;

            string code = dgvCoupons.CurrentRow.Cells["coupon_code"]?.Value?.ToString() ?? "";
            if (MessageBox.Show($"Delete coupon {code}?", "Confirm", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;

            try
            {
                using var conn = DB.GetConnection();
                conn.Open();
                DB.EnsureCouponSchema(conn);

                using (var phones = new MySqlCommand("DELETE FROM inv_coupon_phones WHERE coupon_id=@id", conn))
                {
                    phones.Parameters.AddWithValue("@id", id);
                    phones.ExecuteNonQuery();
                }

                using var cmd = new MySqlCommand("DELETE FROM inv_coupons WHERE id=@id", conn);
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();

                ReloadCoupons();
                if (editingCouponId == id)
                    ResetCouponForm();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to delete coupon.\n" + ex.Message);
            }
        }
    }
}
