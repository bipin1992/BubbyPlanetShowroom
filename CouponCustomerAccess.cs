using System;
using System.Collections.Generic;
using System.Text;
using MySql.Data.MySqlClient;

namespace BubbyPlanetShowroom
{
    public readonly struct CouponPhoneUse
    {
        public bool HasAssignments { get; init; }
        public bool PhoneIsAssigned { get; init; }
        public int RedeemedCount { get; init; }
        public bool SpecialOnly { get; init; }
    }

    public sealed class CouponPhoneGateResult
    {
        public bool Allowed { get; init; }
        public string Status { get; init; } = "";
        public string Message { get; init; } = "";
    }

    /// <summary>
    /// Every coupon needs a 10-digit mobile so Uses / phone can be checked.
    /// All customers: any new or old number, until that number hits the limit.
    /// Special: only assigned mobiles. A full return gives the use back.
    /// </summary>
    public static class CouponCustomerAccess
    {
        public const string SqlOrderStillHasItems =
            "EXISTS (SELECT 1 FROM inv_order_details d WHERE d.order_id = o.id AND (IFNULL(d.qty,0) - IFNULL(d.return_qty,0)) > 0)";

        public static string NormalizePhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
                return "";

            var digits = new System.Text.StringBuilder(phone.Length);
            foreach (char ch in phone)
            {
                if (char.IsDigit(ch))
                    digits.Append(ch);
            }

            string text = digits.ToString();
            if (text.Length > 10)
                text = text.Substring(text.Length - 10);
            return text;
        }

        public static bool IsMobile(string? phone)
        {
            return NormalizePhone(phone).Length == 10;
        }

        public static int AllowedUses(int usesPerPhone)
        {
            return usesPerPhone < 1 ? 1 : usesPerPhone;
        }

        public static int UsesLeft(int usesPerPhone, int redeemedCount)
        {
            int left = AllowedUses(usesPerPhone) - Math.Max(0, redeemedCount);
            return left < 0 ? 0 : left;
        }

        public sealed class RankBand
        {
            public int From { get; init; }
            public int To { get; init; }

            public override string ToString()
            {
                return "Ranks " + From + "–" + To;
            }
        }

        public const int MaxTopList = 5000;

        public static int NormalizeTopCount(int typed)
        {
            if (typed < 1)
                return 10;
            if (typed > MaxTopList)
                return MaxTopList;
            return typed;
        }

        public static RankBand[] BandsFor(int listSize)
        {
            int size = listSize < 1 ? 1 : listSize;
            if (size > MaxTopList)
                size = MaxTopList;
            var bands = new System.Collections.Generic.List<RankBand>();
            for (int start = 1; start <= size; start += 10)
            {
                int end = start + 9;
                if (end > size)
                    end = size;
                bands.Add(new RankBand { From = start, To = end });
            }

            return bands.ToArray();
        }

        public static bool RankInBand(int rank, int fromRank, int toRank)
        {
            return rank >= fromRank && rank <= toRank;
        }

        public readonly struct HeldCoupon
        {
            public string Phone { get; init; }
            public string Code { get; init; }
            public string CustomerName { get; init; }
        }

        /// <summary>
        /// A mobile can hold one coupon. Returns the numbers in this range that already have one.
        /// </summary>
        public static List<HeldCoupon> CustomersAlreadyHoldingACoupon(
            IEnumerable<string> phones,
            IReadOnlyDictionary<string, string> couponByPhone,
            IReadOnlyDictionary<string, string>? nameByPhone = null)
        {
            var taken = new List<HeldCoupon>();
            var seen = new HashSet<string>();
            foreach (string raw in phones)
            {
                string phone = NormalizePhone(raw);
                if (phone.Length != 10 || !seen.Add(phone))
                    continue;
                if (!couponByPhone.TryGetValue(phone, out string? code) || string.IsNullOrWhiteSpace(code))
                    continue;

                string name = "";
                if (nameByPhone != null && nameByPhone.TryGetValue(phone, out string? foundName))
                    name = foundName ?? "";
                taken.Add(new HeldCoupon
                {
                    Phone = phone,
                    Code = CouponCalculations.NormalizeCode(code),
                    CustomerName = name.Trim()
                });
            }

            return taken;
        }

        public static string BlockedBecauseAlreadyAssigned(IReadOnlyList<HeldCoupon> taken)
        {
            var text = new StringBuilder();
            text.Append("One customer can have only one coupon. Nothing was assigned.");
            text.AppendLine();
            text.Append(taken.Count).Append(taken.Count == 1 ? " already has a coupon:" : " already have a coupon:");
            int shown = taken.Count < 8 ? taken.Count : 8;
            for (int i = 0; i < shown; i++)
            {
                HeldCoupon item = taken[i];
                text.AppendLine();
                if (item.CustomerName.Length > 0)
                    text.Append(item.CustomerName).Append("  ");
                text.Append(item.Phone).Append("  ").Append(item.Code);
            }

            if (taken.Count > shown)
            {
                text.AppendLine();
                text.Append("and ").Append(taken.Count - shown).Append(" more.");
            }

            return text.ToString();
        }

        public static (bool found, int fromRank, int toRank) ClipRankRange(int fromRank, int toRank, int listSize)
        {
            int start = fromRank < 1 ? 1 : fromRank;
            int end = toRank < 1 ? start : toRank;
            if (listSize < 1 || start > end || start > listSize)
                return (false, start, end);
            if (end > listSize)
                end = listSize;
            return (true, start, end);
        }

        public static (DateTime From, DateTime ToExclusive) ThisMonth(DateTime today)
        {
            DateTime from = new DateTime(today.Year, today.Month, 1);
            return (from, from.AddMonths(1));
        }

        public static CouponPhoneGateResult CheckAssignedUse(
            string? code,
            string? phone,
            bool hasAssignments,
            bool phoneIsAssigned,
            int usesPerPhone,
            int redeemedCount,
            bool specialOnly = false,
            DateTime? validTo = null)
        {
            string normalizedCode = CouponCalculations.NormalizeCode(code);
            string normalizedPhone = NormalizePhone(phone);
            if (specialOnly && !hasAssignments)
            {
                return new CouponPhoneGateResult
                {
                    Allowed = false,
                    Status = "Assign mobiles",
                    Message = $"Coupon {normalizedCode} special customers ke liye hai. Unka mobile Top Customers me daalo."
                };
            }

            if (normalizedPhone.Length != 10)
            {
                string why = hasAssignments
                    ? $"Coupon {normalizedCode} sirf assigned numbers par lagega."
                    : $"Coupon {normalizedCode} ke liye mobile chahiye, taaki har number ki limit lage.";
                return new CouponPhoneGateResult
                {
                    Allowed = false,
                    Status = "Enter mobile",
                    Message = "Customer ka 10 digit mobile daalo. " + why
                };
            }

            if (hasAssignments && !phoneIsAssigned)
            {
                return new CouponPhoneGateResult
                {
                    Allowed = false,
                    Status = "Not for this number",
                    Message = $"Coupon {normalizedCode} is number {normalizedPhone} par assigned nahi hai."
                };
            }

            int allowed = AllowedUses(usesPerPhone);
            int used = Math.Max(0, redeemedCount);
            if (used >= allowed)
            {
                string until = validTo.HasValue
                    ? "\n" + validTo.Value.ToString("dd-MMM-yyyy") + " tak valid hai."
                    : "";
                return new CouponPhoneGateResult
                {
                    Allowed = false,
                    Status = "Already used",
                    Message = $"Yeh customer coupon {normalizedCode} ko {used} mein se {allowed} baar laga chuka hai. Dubara nahi lagega.{until}"
                };
            }

            return new CouponPhoneGateResult { Allowed = true };
        }

        /// <summary>
        /// Date window first, then the uses saved on the coupon. Two uses means the third apply is refused.
        /// </summary>
        public static CouponPhoneGateResult CheckDateAndUses(
            string? code,
            DateTime today,
            DateTime validFrom,
            DateTime validTo,
            bool isActive,
            int usesPerPhone,
            int redeemedCount)
        {
            string normalized = CouponCalculations.NormalizeCode(code);
            string status = CouponCalculations.StatusOn(today, validFrom, validTo, isActive);
            if (status == "Valid" && !CouponCalculations.IsWithinValidity(today, validFrom, validTo))
                status = CouponCalculations.CalendarDate(today) < CouponCalculations.CalendarDate(validFrom)
                    ? "Upcoming"
                    : "Expired";

            if (status != "Valid")
            {
                return new CouponPhoneGateResult
                {
                    Allowed = false,
                    Status = status,
                    Message = CouponCalculations.WindowMessage(normalized, status, validFrom, validTo, today)
                };
            }

            int allowed = AllowedUses(usesPerPhone);
            int used = Math.Max(0, redeemedCount);
            if (used >= allowed)
            {
                return new CouponPhoneGateResult
                {
                    Allowed = false,
                    Status = "Already used",
                    Message = "Yeh customer coupon " + normalized + " ko " + used + " mein se " + allowed
                        + " baar laga chuka hai. Dubara nahi lagega.\n"
                        + validTo.ToString("dd-MMM-yyyy") + " tak valid hai."
                };
            }

            return new CouponPhoneGateResult
            {
                Allowed = true,
                Status = "Valid",
                Message = validTo.ToString("dd-MMM-yyyy") + " tak valid hai. " + used + " mein se " + allowed + " baar use hua."
            };
        }

        public static CouponPhoneUse ReadUse(MySqlConnection conn, string code, string? phone)
        {
            string normalizedCode = CouponCalculations.NormalizeCode(code);
            string normalizedPhone = NormalizePhone(phone);

            int assignedCount = Scalar(conn, @"
SELECT COUNT(*)
FROM inv_coupon_phones p
INNER JOIN inv_coupons c ON c.id = p.coupon_id
WHERE c.coupon_code = @code", normalizedCode, null);

            bool specialOnly = Scalar(conn, @"
SELECT IFNULL(MAX(for_special),0)
FROM inv_coupons
WHERE coupon_code = @code", normalizedCode, null) > 0;

            bool phoneIsAssigned = false;
            if (normalizedPhone.Length == 10)
            {
                phoneIsAssigned = Scalar(conn, @"
SELECT COUNT(*)
FROM inv_coupon_phones p
INNER JOIN inv_coupons c ON c.id = p.coupon_id
WHERE c.coupon_code = @code
  AND p.phone = @phone", normalizedCode, normalizedPhone) > 0;
            }

            int redeemed = 0;
            if (normalizedPhone.Length == 10)
            {
                redeemed = Scalar(conn, @"
SELECT COUNT(*)
FROM inv_orders o
INNER JOIN inv_customers cu ON cu.id = o.customer_id
WHERE UPPER(TRIM(IFNULL(o.coupon_code,''))) = @code
  AND TRIM(IFNULL(cu.phone,'')) = @phone
  AND " + SqlOrderStillHasItems, normalizedCode, normalizedPhone);
            }

            return new CouponPhoneUse
            {
                HasAssignments = assignedCount > 0,
                PhoneIsAssigned = phoneIsAssigned,
                RedeemedCount = redeemed,
                SpecialOnly = specialOnly || assignedCount > 0
            };
        }

        private static int Scalar(MySqlConnection conn, string sql, string code, string? phone)
        {
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@code", code);
            if (phone != null)
                cmd.Parameters.AddWithValue("@phone", phone);
            object value = cmd.ExecuteScalar();
            if (value == null || value is DBNull)
                return 0;
            return Convert.ToInt32(value);
        }
    }
}
