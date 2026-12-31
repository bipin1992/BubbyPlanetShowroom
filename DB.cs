
using Microsoft.VisualBasic.ApplicationServices;
using MySql.Data.MySqlClient;
using System;
using System.Data;

namespace BubbyPlanetShowroom
{
    public static class DB
    {
        // Local:
        private const string ConnectionString = "server=localhost;user=root;password=;database=showroom_db;";

        //// Hosted server:
        //private const string ConnectionString = "server=srv529.hstgr.io;user=u608223022_bubbyplanet;password=m9YG=S13Tb>J;database=u608223022_showroom;";

        public static MySqlConnection GetConnection()
        {
            return new MySqlConnection(ConnectionString);
        }


        public static DataTable GetData(string query)
        {
            using var con = GetConnection();
            using var da = new MySqlDataAdapter(query, con);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public static void Execute(string query)
        {
            using var con = GetConnection();
            con.Open();
            using var cmd = new MySqlCommand(query, con);
            cmd.ExecuteNonQuery();

            //MainForm.OnStockUpdated();
        }

        public static void EnsureColumnExists(MySqlConnection conn, string tableName, string columnName, string definition)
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

        public static void EnsureColumnDefinition(MySqlConnection conn, string tableName, string columnName, string definition)
        {
            // Safe, best-effort: keeps existing values but ensures future updates behave correctly.
            // If the column doesn't exist, caller should have created it via EnsureColumnExists.
            try
            {
                using (MySqlCommand alterCmd = new MySqlCommand(
                    $"ALTER TABLE `{tableName}` MODIFY COLUMN `{columnName}` {definition}", conn))
                {
                    alterCmd.ExecuteNonQuery();
                }
            }
            catch
            {
                // Ignore (older MySQL versions / permissions). App will still run with explicit updates.
            }
        }

        public static void EnsureAgeDiscountSchema(MySqlConnection conn)
        {
            // Track when stock first came in (used for age-based discounts)
            EnsureColumnExists(conn, "inv_stock", "date_added", "DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP");
            EnsureColumnExists(conn, "inv_stock", "last_updated", "DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP");

            // Critical: date_added must NOT auto-update on quantity changes.
            EnsureColumnDefinition(conn, "inv_stock", "date_added", "DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP");

            // Keep last_updated as the changing timestamp (either app-driven or DB-driven).
            EnsureColumnDefinition(conn, "inv_stock", "last_updated", "DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP");

            string createRules = @"
CREATE TABLE IF NOT EXISTS inv_age_discount_rules
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    rule_name VARCHAR(120) NOT NULL,
    main_category VARCHAR(80) NULL,
    item_code VARCHAR(80) NULL,
    min_age_months INT NOT NULL DEFAULT 0,
    discount_percent DECIMAL(6,2) NOT NULL DEFAULT 0,
    is_active TINYINT(1) NOT NULL DEFAULT 1,
    date_added DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);";

            using (var cmd = new MySqlCommand(createRules, conn))
            {
                cmd.ExecuteNonQuery();
            }

            // Additional filters for specific segments (e.g. Clothes->Party->Girls)
            EnsureColumnExists(conn, "inv_age_discount_rules", "sub_category", "VARCHAR(80) NULL");
            EnsureColumnExists(conn, "inv_age_discount_rules", "gender", "VARCHAR(40) NULL");
            EnsureColumnExists(conn, "inv_age_discount_rules", "staff_only", "TINYINT(1) NOT NULL DEFAULT 0");

            EnsureCouponSchema(conn);
        }

        public static void EnsureCouponSchema(MySqlConnection conn)
        {
            string createCoupons = @"
CREATE TABLE IF NOT EXISTS inv_coupons
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    coupon_code VARCHAR(40) NOT NULL,
    title VARCHAR(120) NOT NULL,
    valid_from DATE NOT NULL,
    valid_to DATE NOT NULL,
    min_purchase_amount DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    discount_amount DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    is_active TINYINT(1) NOT NULL DEFAULT 1,
    date_added DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_inv_coupons_code (coupon_code)
);";

            using (var cmd = new MySqlCommand(createCoupons, conn))
            {
                cmd.ExecuteNonQuery();
            }

            EnsureColumnExists(conn, "inv_coupons", "min_purchase_amount", "DECIMAL(12,2) NOT NULL DEFAULT 0.00");
            EnsureColumnExists(conn, "inv_coupons", "discount_amount", "DECIMAL(12,2) NOT NULL DEFAULT 0.00");
            EnsureColumnExists(conn, "inv_coupons", "discount_type", "VARCHAR(10) NOT NULL DEFAULT 'fixed'");
            EnsureColumnExists(conn, "inv_coupons", "discount_percent", "DECIMAL(6,2) NOT NULL DEFAULT 0.00");
            EnsureColumnExists(conn, "inv_coupons", "uses_per_phone", "INT NOT NULL DEFAULT 1");
            EnsureColumnExists(conn, "inv_coupons", "offer_message", "VARCHAR(1000) NULL");
            EnsureColumnExists(conn, "inv_coupons", "for_special", "TINYINT(1) NOT NULL DEFAULT 0");

            string createPhones = @"
CREATE TABLE IF NOT EXISTS inv_coupon_phones
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    coupon_id INT NOT NULL,
    phone VARCHAR(15) NOT NULL,
    date_added DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_coupon_phone (coupon_id, phone),
    KEY ix_coupon_phone_phone (phone)
);";
            using (var phones = new MySqlCommand(createPhones, conn))
            {
                phones.ExecuteNonQuery();
            }

            EnsureOneCouponPerPhone(conn);
            EnsureColumnExists(conn, "inv_coupon_phones", "customer_id", "INT NULL");
            EnsureColumnExists(conn, "inv_coupon_phones", "assign_note", "VARCHAR(80) NULL");
            AttachCouponToFirstCustomer(conn);

            string createSends = @"
CREATE TABLE IF NOT EXISTS inv_coupon_sends
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    phone VARCHAR(15) NOT NULL,
    customer_id INT NULL,
    coupon_code VARCHAR(40) NOT NULL,
    whatsapp_status VARCHAR(40) NOT NULL,
    sms_status VARCHAR(40) NOT NULL,
    sent_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY ix_coupon_send_phone (phone)
);";
            using (var sends = new MySqlCommand(createSends, conn))
            {
                sends.ExecuteNonQuery();
            }

            string createFilterReports = @"
CREATE TABLE IF NOT EXISTS inv_coupon_filter_reports
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    filter_label VARCHAR(80) NOT NULL,
    rank_from INT NOT NULL,
    rank_to INT NOT NULL,
    report_text MEDIUMTEXT NOT NULL,
    sent_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY ix_filter_report_when (sent_at)
);";
            using (var reports = new MySqlCommand(createFilterReports, conn))
            {
                reports.ExecuteNonQuery();
            }
        }

        static void AttachCouponToFirstCustomer(MySqlConnection conn)
        {
            using var cmd = new MySqlCommand(@"
UPDATE inv_coupon_phones p
INNER JOIN (
    SELECT phone, id AS customer_id
    FROM (
        SELECT
            TRIM(c.phone) AS phone,
            c.id,
            ROW_NUMBER() OVER (
                PARTITION BY TRIM(c.phone)
                ORDER BY IFNULL(s.total_purchase, 0) DESC, IFNULL(s.bill_count, 0) DESC, c.id
            ) AS rn
        FROM inv_customers c
        LEFT JOIN (
            SELECT
                o.customer_id,
                ROUND(IFNULL(SUM(GREATEST(0,
                    IFNULL((SELECT SUM(IFNULL(x.net_amount, 0)) FROM inv_order_details x WHERE x.order_id = o.id), 0)
                    - CASE WHEN IFNULL(o.coupon_allocated, 0) = 1 THEN 0 ELSE IFNULL(o.coupon_discount, 0) END
                )), 0), 2) AS total_purchase,
                COUNT(DISTINCT o.id) AS bill_count
            FROM inv_orders o
            GROUP BY o.customer_id
        ) s ON s.customer_id = c.id
        WHERE TRIM(IFNULL(c.phone, '')) <> ''
    ) picked
    WHERE rn = 1
) best ON best.phone = TRIM(p.phone)
SET p.customer_id = best.customer_id
WHERE IFNULL(p.customer_id, 0) = 0", conn);
            cmd.ExecuteNonQuery();
        }

        static void EnsureOneCouponPerPhone(MySqlConnection conn)
        {
            using (var exists = new MySqlCommand(@"
SELECT COUNT(*)
FROM information_schema.statistics
WHERE table_schema = DATABASE()
  AND table_name = 'inv_coupon_phones'
  AND index_name = 'uq_one_coupon_per_phone'", conn))
            {
                if (Convert.ToInt32(exists.ExecuteScalar()) > 0)
                    return;
            }

            using (var duplicates = new MySqlCommand(@"
SELECT COUNT(*) FROM (
    SELECT phone FROM inv_coupon_phones GROUP BY phone HAVING COUNT(*) > 1
) d", conn))
            {
                if (Convert.ToInt32(duplicates.ExecuteScalar()) > 0)
                    return;
            }

            using var alter = new MySqlCommand(
                "ALTER TABLE inv_coupon_phones ADD UNIQUE KEY uq_one_coupon_per_phone (phone)", conn);
            alter.ExecuteNonQuery();
        }

        public static void EnsureOrderCouponColumns(MySqlConnection conn)
        {
            EnsureColumnExists(conn, "inv_orders", "coupon_code", "VARCHAR(40) NULL");
            EnsureColumnExists(conn, "inv_orders", "coupon_discount", "DECIMAL(12,2) NOT NULL DEFAULT 0.00");
            EnsureColumnExists(conn, "inv_orders", "coupon_allocated", "TINYINT(1) NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, "inv_order_details", "coupon_share", "DECIMAL(12,2) NOT NULL DEFAULT 0.00");
        }

        public static void EnsureClosingBalanceSchema(MySqlConnection conn)
        {
            string createClosing = @"
CREATE TABLE IF NOT EXISTS daily_cash_closing
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    closing_date DATE NOT NULL,
    opening_balance DECIMAL(12,2) NOT NULL DEFAULT 0,
    cash_sales DECIMAL(12,2) NOT NULL DEFAULT 0,
    other_cash_in DECIMAL(12,2) NOT NULL DEFAULT 0,
    cash_in_reason VARCHAR(300) NULL,
    shop_expense DECIMAL(12,2) NOT NULL DEFAULT 0,
    staff_advance DECIMAL(12,2) NOT NULL DEFAULT 0,
    vendor_payment DECIMAL(12,2) NOT NULL DEFAULT 0,
    bank_deposit DECIMAL(12,2) NOT NULL DEFAULT 0,
    refund_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
    other_cash_out DECIMAL(12,2) NOT NULL DEFAULT 0,
    cash_out_reason VARCHAR(300) NULL,
    counter_left_for_tomorrow DECIMAL(12,2) NOT NULL DEFAULT 0,
    cash_given_to_owner DECIMAL(12,2) NOT NULL DEFAULT 0,
    total_cash_in_hand DECIMAL(12,2) NOT NULL DEFAULT 0,
    total_cash_out DECIMAL(12,2) NOT NULL DEFAULT 0,
    available_before_closing DECIMAL(12,2) NOT NULL DEFAULT 0,
    expected_owner_cash DECIMAL(12,2) NOT NULL DEFAULT 0,
    difference_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
    note VARCHAR(500) NULL,
    created_by_user VARCHAR(100) NOT NULL,
    created_by_role VARCHAR(50) NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_daily_cash_closing_date (closing_date),
    INDEX ix_daily_cash_closing_created_at (created_at)
);";

            using (MySqlCommand cmd = new MySqlCommand(createClosing, conn))
            {
                cmd.ExecuteNonQuery();
            }

            EnsureColumnExists(conn, "daily_cash_closing", "cash_in_reason", "VARCHAR(300) NULL");
            EnsureColumnExists(conn, "daily_cash_closing", "cash_out_reason", "VARCHAR(300) NULL");
            EnsureColumnExists(conn, "daily_cash_closing", "is_shop_closed", "TINYINT(1) NOT NULL DEFAULT 0");

            string createMovements = @"
CREATE TABLE IF NOT EXISTS daily_cash_movements
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    closing_id INT NOT NULL,
    movement_date DATE NOT NULL,
    movement_type VARCHAR(10) NOT NULL,
    amount DECIMAL(12,2) NOT NULL DEFAULT 0,
    reason VARCHAR(300) NOT NULL,
    created_by_user VARCHAR(100) NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX ix_daily_cash_movements_closing_id (closing_id),
    INDEX ix_daily_cash_movements_date_type (movement_date, movement_type),
    CONSTRAINT fk_daily_cash_movements_closing
        FOREIGN KEY (closing_id) REFERENCES daily_cash_closing(id)
        ON DELETE CASCADE
);";

            using (MySqlCommand movementCmd = new MySqlCommand(createMovements, conn))
            {
                movementCmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Cash/Online money movement for returns (refund out) and exchanges (balance collect in).
        /// Used by Closing Balance so counter cash reflects Cash settlements.
        /// </summary>
        public static void EnsureReturnSettlementSchema(MySqlConnection conn)
        {
            string create = @"
CREATE TABLE IF NOT EXISTS inv_return_settlements
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    order_id INT NOT NULL,
    settlement_type VARCHAR(20) NOT NULL,
    payment_method VARCHAR(40) NOT NULL,
    amount DECIMAL(12,2) NOT NULL DEFAULT 0,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX ix_return_settlements_order (order_id),
    INDEX ix_return_settlements_date_method (created_at, payment_method, settlement_type)
);";
            using (MySqlCommand cmd = new MySqlCommand(create, conn))
            {
                cmd.ExecuteNonQuery();
            }
        }

        public static void EnsurePricingSchema(MySqlConnection conn)
        {
            string createSettings = @"
CREATE TABLE IF NOT EXISTS pricing_settings
(
    id INT NOT NULL PRIMARY KEY,
    monthly_rent DECIMAL(12,2) NOT NULL DEFAULT 30000.00,
    monthly_salary DECIMAL(12,2) NOT NULL DEFAULT 30000.00,
    expected_monthly_sales DECIMAL(12,2) NOT NULL DEFAULT 3000.00,
    discount_percent DECIMAL(6,2) NOT NULL DEFAULT 0.00,
    price_ending_digit TINYINT NOT NULL DEFAULT 9,
    total_transport_cost DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    total_parcel_quantity INT NOT NULL DEFAULT 1,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP
);";
            using (MySqlCommand cmd = new MySqlCommand(createSettings, conn))
                cmd.ExecuteNonQuery();

            EnsureColumnExists(conn, "pricing_settings", "total_transport_cost", "DECIMAL(12,2) NOT NULL DEFAULT 0.00");
            EnsureColumnExists(conn, "pricing_settings", "total_parcel_quantity", "INT NOT NULL DEFAULT 1");

            using (MySqlCommand seed = new MySqlCommand(
                @"INSERT IGNORE INTO pricing_settings
                    (id, monthly_rent, monthly_salary, expected_monthly_sales, discount_percent, price_ending_digit,
                     total_transport_cost, total_parcel_quantity)
                  VALUES
                    (1, 30000.00, 30000.00, 3000.00, 0.00, 9, 0.00, 1)",
                conn))
            {
                seed.ExecuteNonQuery();
            }

            using (MySqlCommand clearUnused = new MySqlCommand(
                @"UPDATE pricing_settings
                  SET discount_percent = 0,
                      total_transport_cost = 0,
                      total_parcel_quantity = 1
                  WHERE discount_percent <> 0
                     OR total_transport_cost <> 0
                     OR total_parcel_quantity <> 1",
                conn))
            {
                clearUnused.ExecuteNonQuery();
            }

            string createSlabs = @"
CREATE TABLE IF NOT EXISTS pricing_profit_slabs
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    min_purchase_cost DECIMAL(12,2) NOT NULL DEFAULT 0,
    max_purchase_cost DECIMAL(12,2) NULL,
    margin_percent DECIMAL(6,2) NOT NULL DEFAULT 0,
    sort_order INT NOT NULL DEFAULT 0,
    INDEX ix_pricing_profit_slabs_sort (sort_order, min_purchase_cost)
);";
            using (MySqlCommand cmd = new MySqlCommand(createSlabs, conn))
                cmd.ExecuteNonQuery();

            using (MySqlCommand countCmd = new MySqlCommand("SELECT COUNT(*) FROM pricing_profit_slabs", conn))
            {
                long count = Convert.ToInt64(countCmd.ExecuteScalar() ?? 0);
                if (count == 0 || PricingSlabsAreAllZero(conn))
                {
                    using (MySqlCommand clear = new MySqlCommand("DELETE FROM pricing_profit_slabs", conn))
                        clear.ExecuteNonQuery();
                    InsertDefaultPricingSlabs(conn);
                }
                else
                {
                    SplitLegacyZeroToFiveHundredSlab(conn);
                }
            }
        }

        private static bool PricingSlabsAreAllZero(MySqlConnection conn)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "SELECT COUNT(*) FROM pricing_profit_slabs WHERE margin_percent <> 0",
                conn);
            return Convert.ToInt64(cmd.ExecuteScalar() ?? 0) == 0;
        }

        private static bool HasFineLowSlabs(MySqlConnection conn)
        {
            using MySqlCommand cmd = new MySqlCommand(
                @"SELECT COUNT(*) FROM pricing_profit_slabs
                  WHERE min_purchase_cost = 0 AND max_purchase_cost = 50",
                conn);
            return Convert.ToInt64(cmd.ExecuteScalar() ?? 0) > 0;
        }

        private static void SplitLegacyZeroToFiveHundredSlab(MySqlConnection conn)
        {
            if (HasFineLowSlabs(conn))
                return;

            decimal lowMargin = 45m;
            using (MySqlCommand find = new MySqlCommand(
                @"SELECT margin_percent FROM pricing_profit_slabs
                  WHERE min_purchase_cost = 0 AND max_purchase_cost = 500
                  LIMIT 1",
                conn))
            {
                object? value = find.ExecuteScalar();
                if (value == null || value == DBNull.Value)
                    return;
                lowMargin = Convert.ToDecimal(value);
                if (lowMargin <= 0m)
                    lowMargin = 45m;
            }

            using (MySqlCommand delete = new MySqlCommand(
                @"DELETE FROM pricing_profit_slabs
                  WHERE min_purchase_cost = 0 AND max_purchase_cost = 500",
                conn))
                delete.ExecuteNonQuery();

            using (MySqlCommand bump = new MySqlCommand(
                "UPDATE pricing_profit_slabs SET sort_order = sort_order + 6",
                conn))
                bump.ExecuteNonQuery();

            decimal[,] bands =
            {
                { 0m, 50m },
                { 50m, 100m },
                { 100m, 200m },
                { 200m, 300m },
                { 300m, 400m },
                { 400m, 500m }
            };
            for (int i = 0; i < bands.GetLength(0); i++)
            {
                using MySqlCommand insert = new MySqlCommand(
                    @"INSERT INTO pricing_profit_slabs
                        (min_purchase_cost, max_purchase_cost, margin_percent, sort_order)
                      VALUES
                        (@min, @max, @margin, @sort)",
                    conn);
                insert.Parameters.AddWithValue("@min", bands[i, 0]);
                insert.Parameters.AddWithValue("@max", bands[i, 1]);
                insert.Parameters.AddWithValue("@margin", lowMargin);
                insert.Parameters.AddWithValue("@sort", i);
                insert.ExecuteNonQuery();
            }
        }

        private static void InsertDefaultPricingSlabs(MySqlConnection conn)
        {
            int order = 0;
            foreach (ProfitMarginSlab slab in PricingSettings.CreateDefaultSlabs())
            {
                using MySqlCommand cmd = new MySqlCommand(
                    @"INSERT INTO pricing_profit_slabs
                        (min_purchase_cost, max_purchase_cost, margin_percent, sort_order)
                      VALUES
                        (@min, @max, @margin, @sort)",
                    conn);
                cmd.Parameters.AddWithValue("@min", slab.MinPurchaseCost);
                cmd.Parameters.AddWithValue("@max", (object?)slab.MaxPurchaseCost ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@margin", slab.MarginPercent);
                cmd.Parameters.AddWithValue("@sort", order++);
                cmd.ExecuteNonQuery();
            }
        }

        public static void EnsureSpecialCustomerSchema(MySqlConnection conn)
        {
            EnsureColumnExists(conn, "inv_customers", "reward_last_order_id", "INT NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, "inv_customers", "reward_return_adjust", "DECIMAL(12,2) NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, "inv_orders", "special_return_open", "TINYINT(1) NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, "inv_orders", "special_return_note", "VARCHAR(200) NULL");
            EnsureColumnExists(conn, "inv_orders", "special_return_at", "DATETIME NULL");
            EnsureColumnExists(conn, "inv_orders", "special_return_by", "VARCHAR(100) NULL");

            string createResets = @"
CREATE TABLE IF NOT EXISTS inv_reward_resets
(
    id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    phone VARCHAR(20) NOT NULL,
    customer_name VARCHAR(160) NOT NULL,
    previous_order_id INT NOT NULL DEFAULT 0,
    reset_to_order_id INT NOT NULL DEFAULT 0,
    cleared_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
    note VARCHAR(200) NULL,
    created_by VARCHAR(100) NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY ix_reward_resets_phone (phone)
);";
            using (MySqlCommand cmd = new MySqlCommand(createResets, conn))
                cmd.ExecuteNonQuery();

            EnsureColumnExists(conn, "inv_reward_resets", "reward_percent", "DECIMAL(6,2) NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, "inv_customers", "manual_reward_percent", "DECIMAL(6,2) NOT NULL DEFAULT 0");
        }

    }
}
