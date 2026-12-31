using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace BubbyPlanetShowroom
{
    /// <summary>
    /// Receipt reward-label text. DB membership name is preferred;
    /// otherwise the old threshold-only label is kept.
    /// </summary>
    public static class ReceiptCalculations
    {
        public static string FormatMembershipLabel(
            string? membershipName,
            decimal minPurchase,
            decimal discountPercent)
        {
            string dbName = (membershipName ?? "").Trim();
            if (dbName.Length > 0)
                return $"{dbName} (₹{minPurchase:N0}+, {discountPercent:0.##}% off)";

            return $"₹{minPurchase:N0}+ ({discountPercent:0.##}% off)";
        }

        /// <summary>
        /// A saved coupon code applies even when its rupee amount is blank or zero.
        /// Money off still needs a number; the code itself does not.
        /// </summary>
        public static bool ShouldPrintSaleCoupon(string? couponCode)
        {
            return !string.IsNullOrWhiteSpace(couponCode);
        }

        public static bool ShouldPrintCoupon(string? couponCode, decimal couponDiscount)
        {
            return ShouldPrintSaleCoupon(couponCode) && couponDiscount > 0m;
        }

        /// <summary>
        /// Extra receipt lines when a coupon code was applied.
        /// Discount may be 0. No code means the old grand-total footer.
        /// </summary>
        public static string[] CouponBillLines(string? couponCode, decimal couponDiscount, decimal payable)
        {
            if (!ShouldPrintSaleCoupon(couponCode))
                return Array.Empty<string>();

            return new[]
            {
                "Coupon: " + CouponCalculations.NormalizeCode(couponCode),
                "Coupon Discount: -" + couponDiscount.ToString("0.00"),
                "PAYABLE: " + payable.ToString("0.00")
            };
        }

        public readonly struct SaleCuts
        {
            public decimal Gross { get; init; }
            public decimal MallRupees { get; init; }
            public decimal MallPercent { get; init; }
            public decimal ManualRupees { get; init; }
            public decimal ManualPercent { get; init; }
            public decimal RewardPercent { get; init; }
            public decimal RewardRupees { get; init; }
            public string CouponCode { get; init; }
            public decimal CouponPercent { get; init; }
            public decimal CouponRupees { get; init; }
            public decimal Payable { get; init; }
        }

        public static void SplitLineCuts(
            decimal price,
            int qty,
            decimal mallPercent,
            decimal manualPercent,
            decimal rewardPercent,
            decimal couponPercent,
            out decimal gross,
            out decimal net,
            out decimal mallRupees,
            out decimal manualRupees,
            out decimal rewardRupees,
            out decimal couponRupees)
        {
            if (qty < 0)
                qty = 0;
            mallPercent = NonNegative(mallPercent);
            manualPercent = NonNegative(manualPercent);
            rewardPercent = NonNegative(rewardPercent);
            couponPercent = NonNegative(couponPercent);
            decimal combined = mallPercent + manualPercent + rewardPercent + couponPercent;
            if (combined > 100m)
                combined = 100m;

            gross = Round2(price * qty);
            net = Round2((price - (price * combined / 100m)) * qty);
            decimal cut = gross - net;
            if (cut < 0m)
                cut = 0m;

            decimal weight = mallPercent + manualPercent + rewardPercent + couponPercent;
            if (weight <= 0m || cut <= 0m)
            {
                mallRupees = 0m;
                manualRupees = 0m;
                rewardRupees = 0m;
                couponRupees = 0m;
                return;
            }

            mallRupees = Round2(cut * mallPercent / weight);
            manualRupees = Round2(cut * manualPercent / weight);
            rewardRupees = Round2(cut * rewardPercent / weight);
            couponRupees = Round2(cut - mallRupees - manualRupees - rewardRupees);
            if (couponPercent <= 0m)
            {
                if (rewardPercent > 0m)
                    rewardRupees = Round2(rewardRupees + couponRupees);
                else if (manualPercent > 0m)
                    manualRupees = Round2(manualRupees + couponRupees);
                else
                    mallRupees = Round2(mallRupees + couponRupees);
                couponRupees = 0m;
            }
        }

        public static string[] SaleBillLines(SaleCuts cuts)
        {
            if (cuts.Gross <= 0m && cuts.Payable <= 0m)
                return Array.Empty<string>();

            var lines = new System.Collections.Generic.List<string>
            {
                "Gross: " + Money(cuts.Gross)
            };
            if (cuts.MallRupees > 0m)
                lines.Add(CutLine("Mall discount", cuts.MallPercent, cuts.MallRupees));
            if (cuts.ManualRupees > 0m)
                lines.Add(CutLine("Manual discount", cuts.ManualPercent, cuts.ManualRupees));
            if (cuts.RewardPercent > 0m || cuts.RewardRupees > 0m)
                lines.Add("Reward (" + cuts.RewardPercent.ToString("0.##") + "%): -" + Money(cuts.RewardRupees));
            if (!string.IsNullOrWhiteSpace(cuts.CouponCode) && (cuts.CouponRupees > 0m || cuts.CouponPercent > 0m))
            {
                string coupon = "Coupon " + CouponCalculations.NormalizeCode(cuts.CouponCode);
                if (cuts.CouponPercent > 0m)
                    coupon += " (" + cuts.CouponPercent.ToString("0.##") + "%)";
                lines.Add(coupon + ": -" + Money(cuts.CouponRupees));
            }
            lines.Add("PAYABLE: " + Money(cuts.Payable));
            return lines.ToArray();
        }

        private static string CutLine(string name, decimal percent, decimal rupees)
        {
            string label = name;
            if (percent > 0m)
                label += " (" + percent.ToString("0.##") + "%)";
            return label + ": -" + Money(rupees);
        }

        public static string SaleSummaryText(SaleCuts cuts)
        {
            return string.Join("    ", SaleBillLines(cuts));
        }

        private static decimal NonNegative(decimal value)
        {
            return value < 0m ? 0m : value;
        }

        private static string Money(decimal value)
        {
            return value.ToString("0.00");
        }

        private static decimal Round2(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        public const string InstagramUrl = "https://www.instagram.com/bubbyplanet/";

        /// <summary>Extra paper height for the follow block under Thank you.</summary>
        public const int InstagramFooterHeight = 220;

        public static float DrawInstagramFollow(Graphics g, float pageWidth, float y, Font font)
        {
            y += 8;
            string line1 = "Follow BUBBYPLANET on Instagram";
            string line2 = "for the latest sales and discounts.";
            SizeF size1 = g.MeasureString(line1, font);
            g.DrawString(line1, font, Brushes.Black, (pageWidth - size1.Width) / 2f, y);
            y += 14;
            SizeF size2 = g.MeasureString(line2, font);
            g.DrawString(line2, font, Brushes.Black, (pageWidth - size2.Width) / 2f, y);
            y += 16;

            float dpi = g.DpiX;
            if (float.IsNaN(dpi) || float.IsInfinity(dpi) || dpi < 72f)
                dpi = 203f;

            using Bitmap qr = CreateInstagramQr(dpi);
            // Receipt coordinates are hundredths of an inch. Match bitmap pixels to printer dots
            // so each square stays solid. A stretched gray QR scans in a PDF and fails on thermal paper.
            float dest = qr.Width * 100f / dpi;
            float qrX = (pageWidth - dest) / 2f;

            GraphicsState state = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(qr, qrX, y, dest, dest);
            g.Restore(state);

            y += dest + 6;

            string handle = "instagram.com/bubbyplanet";
            SizeF handleSize = g.MeasureString(handle, font);
            g.DrawString(handle, font, Brushes.Black, (pageWidth - handleSize.Width) / 2f, y);
            y += 16;
            return y;
        }

        /// <summary>
        /// 1-bit QR sized for the printer. Thermal heads turn soft gray edges into speckles a phone cannot read.
        /// </summary>
        private static Bitmap CreateInstagramQr(float dpi)
        {
            var hints = new Dictionary<EncodeHintType, object>
            {
                { EncodeHintType.ERROR_CORRECTION, ErrorCorrectionLevel.M },
                { EncodeHintType.MARGIN, 4 },
                { EncodeHintType.CHARACTER_SET, "UTF-8" }
            };

            BitMatrix matrix = new QRCodeWriter().encode(InstagramUrl, BarcodeFormat.QR_CODE, 0, 0, hints);
            int modules = matrix.Width;
            int dots = DotsPerModule(modules, dpi);
            int px = modules * dots;

            var bmp = new Bitmap(px, px, PixelFormat.Format1bppIndexed);
            bmp.SetResolution(dpi, dpi);
            ColorPalette palette = bmp.Palette;
            palette.Entries[0] = Color.Black;
            palette.Entries[1] = Color.White;
            bmp.Palette = palette;

            BitmapData data = bmp.LockBits(
                new Rectangle(0, 0, px, px),
                ImageLockMode.WriteOnly,
                PixelFormat.Format1bppIndexed);
            try
            {
                int stride = data.Stride;
                byte[] raw = new byte[stride * px];
                for (int i = 0; i < raw.Length; i++)
                    raw[i] = 0xFF;

                for (int moduleY = 0; moduleY < modules; moduleY++)
                {
                    for (int moduleX = 0; moduleX < modules; moduleX++)
                    {
                        if (!matrix[moduleX, moduleY])
                            continue;

                        for (int dy = 0; dy < dots; dy++)
                        {
                            int row = (moduleY * dots + dy) * stride;
                            for (int dx = 0; dx < dots; dx++)
                            {
                                int bit = moduleX * dots + dx;
                                int index = row + (bit >> 3);
                                raw[index] &= (byte)~(0x80 >> (bit & 7));
                            }
                        }
                    }
                }

                Marshal.Copy(raw, 0, data.Scan0, raw.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            return bmp;
        }

        private static int DotsPerModule(int modules, float dpi)
        {
            const float targetInches = 1.28f;
            int dots = (int)Math.Round(targetInches * dpi / modules);
            if (dots < 4)
                dots = 4;

            int maxDots = (int)Math.Floor(1.70f * dpi / modules);
            if (maxDots < 4)
                maxDots = 4;
            if (dots > maxDots)
                dots = maxDots;

            while (modules * dots > 900 && dots > 4)
                dots--;

            return dots;
        }

        public static string[] ReturnCouponLines(string? couponCode, decimal couponShare, bool exchange)
        {
            if (!ShouldPrintCoupon(couponCode, couponShare))
                return Array.Empty<string>();

            string amountLine = exchange
                ? "Coupon on this bill: -" + couponShare.ToString("0.00")
                : "Coupon Discount: -" + couponShare.ToString("0.00");

            return new[]
            {
                "Coupon: " + CouponCalculations.NormalizeCode(couponCode),
                amountLine
            };
        }
    }
}
