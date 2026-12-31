using System;
using System.Collections.Generic;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    /// <summary>
    /// A valid coupon percent replaces mall. Reward stays in the discount.
    /// A fixed offer is rupees / minimum (tests use a ₹1000 minimum).
    /// Return, revenue and closing cash all use that same paid amount.
    /// </summary>
    public class ReceiptMoneyMatrixTests
    {
        private static readonly DateTime Today = new DateTime(2026, 10, 20);

        public static IEnumerable<object[]> SingleLineCases()
        {
            decimal[] prices = { 250m, 1000m, 1180m };
            int[] qtys = { 1, 2, 3 };
            decimal[] gsts = { 0m, 5m, 18m };
            decimal[] malls = { 0m, 10m, 15m };
            decimal[] rewards = { 0m, 10m };
            (string kind, decimal value)[] coupons =
            {
                ("none", 0m),
                ("special", 10m),
                ("special", 20m),
                ("normal", 10m),
                ("fixed", 50m),
                ("fixed", 200m)
            };
            bool[] cashFlags = { true, false };

            foreach (decimal price in prices)
            foreach (int qty in qtys)
            foreach (decimal gst in gsts)
            foreach (decimal mall in malls)
            foreach (decimal reward in rewards)
            foreach (var coupon in coupons)
            foreach (bool cash in cashFlags)
            {
                yield return new object[]
                {
                    price, qty, gst, mall, reward, reward > 0m,
                    0m, false, coupon.kind, coupon.value, cash
                };
            }
        }

        public static IEnumerable<object[]> RewardOffCases()
        {
            foreach (string kind in new[] { "none", "special", "normal", "fixed" })
            foreach (bool cash in new[] { true, false })
            {
                decimal value = kind == "special" || kind == "normal" ? 20m : kind == "fixed" ? 100m : 0m;
                yield return new object[] { 1000m, 2, 18m, 15m, 10m, false, 0m, false, kind, value, cash };
            }
        }

        public static IEnumerable<object[]> ManualMallCases()
        {
            foreach (string kind in new[] { "none", "special", "fixed" })
            foreach (bool cash in new[] { true, false })
            {
                decimal value = kind == "special" ? 20m : kind == "fixed" ? 100m : 0m;
                yield return new object[] { 1000m, 2, 12m, 15m, 10m, true, 20m, true, kind, value, cash };
            }
        }

        public static IEnumerable<object[]> AwkwardMoneyCases()
        {
            yield return new object[] { 99.5m, 3, 5m, 7.5m, 2.5m, true, 0m, false, "special", 20m, true };
            yield return new object[] { 99.5m, 3, 5m, 7.5m, 2.5m, true, 0m, false, "fixed", 10m, false };
            yield return new object[] { 333.33m, 2, 18m, 12.5m, 5m, true, 0m, false, "normal", 15m, true };
            yield return new object[] { 333.33m, 2, 18m, 12.5m, 5m, true, 0m, false, "special", 100m, false };
            yield return new object[] { 40m, 1, 0m, 0m, 0m, false, 0m, false, "fixed", 500m, true };
            yield return new object[] { 1000m, 1, 18m, 90m, 20m, true, 0m, false, "none", 0m, true };
        }

        [Fact]
        public void Matrix_HasMoreThanOneHundredBills()
        {
            int count = 0;
            foreach (object[] _ in SingleLineCases())
                count++;
            foreach (object[] _ in RewardOffCases())
                count++;
            foreach (object[] _ in ManualMallCases())
                count++;
            foreach (object[] _ in AwkwardMoneyCases())
                count++;
            foreach (object[] _ in TwoLineCases())
                count++;

            Assert.True(count >= 100, "Expected at least 100 bills, got " + count + ".");
        }

        [Theory]
        [MemberData(nameof(SingleLineCases))]
        [MemberData(nameof(RewardOffCases))]
        [MemberData(nameof(ManualMallCases))]
        [MemberData(nameof(AwkwardMoneyCases))]
        public void Receipt_RewardCouponMall_AgreesAcrossReturnRevenueAndClosing(
            decimal price,
            int qty,
            decimal gst,
            decimal mall,
            decimal reward,
            bool rewardOn,
            decimal manual,
            bool manualRow,
            string kind,
            decimal couponValue,
            bool cash)
        {
            Bill bill = CheckOut(price, qty, gst, mall, reward, rewardOn, manual, manualRow, kind, couponValue, cash);
            AssertBill(bill, price, qty, gst, mall, reward, rewardOn, manual, manualRow, kind, couponValue, cash);
        }

        public static IEnumerable<object[]> TwoLineCases()
        {
            foreach (decimal mall in new[] { 0m, 10m })
            foreach (bool rewardOn in new[] { false, true })
            foreach (string kind in new[] { "special", "fixed", "normal" })
            foreach (bool cash in new[] { true, false })
            {
                decimal value = kind == "fixed" ? 90m : 20m;
                yield return new object[] { mall, rewardOn ? 10m : 0m, rewardOn, kind, value, cash };
            }
        }

        [Theory]
        [MemberData(nameof(TwoLineCases))]
        public void TwoLines_FixedSplitAndSpecialPercent_ReturnKeepsThePaidSlice(
            decimal mall,
            decimal reward,
            bool rewardOn,
            string kind,
            decimal couponValue,
            bool cash)
        {
            decimal percentA = ShownPercent(kind, couponValue, mall, 0m, false, reward, rewardOn);
            decimal percentB = ShownPercent(kind, couponValue, mall, 0m, false, reward, rewardOn);
            Line first = PriceLine(1000m, 2, 0m, percentA, 400m);
            Line second = PriceLine(500m, 1, 18m, percentB, 150m);
            decimal before = Round2(first.Net + second.Net);
            decimal coupon = CouponRupees(kind, couponValue, before);
            decimal[] shares = CouponCalculations.AllocateEvenByItem(
                coupon,
                new[] { first.Qty, second.Qty },
                new[] { first.Net, second.Net });
            CouponCalculations.CouponAdjustedLine a = CouponCalculations.AddCouponToLine(
                first.Discount, first.Taxable, first.Gst, first.Net, shares[0]);
            CouponCalculations.CouponAdjustedLine b = CouponCalculations.AddCouponToLine(
                second.Discount, second.Taxable, second.Gst, second.Net, shares[1]);

            decimal payable = Round2(a.NetAmount + b.NetAmount);
            Assert.Equal(payable, a.TaxableAmount + a.GstAmount + b.TaxableAmount + b.GstAmount);
            Assert.Equal(coupon, Round2(shares[0] + shares[1]));
            decimal offer = OfferPercent(kind, couponValue);
            if (offer > 0m)
            {
                Assert.Equal(0m, coupon);
                decimal shown = CouponSaleMath.CouponLinePercent(offer, rewardOn ? reward : 0m);
                Assert.Equal(shown, percentA);
                Assert.Equal(shown, percentB);
            }

            decimal reported = CouponCalculations.ReportedBilledSale(payable, coupon, couponInsideLineNets: true);
            decimal closing = cash ? ClosingCashCalculations.CashBillContribution(reported) : 0m;
            Assert.Equal(payable, reported);
            Assert.Equal(payable, SellingCalculations.BilledSaleTotal(reported));
            Assert.Equal(cash ? payable : 0m, closing);

            ReturnLineResult one = ReturnCalculations.ApplyReturn(
                first.Qty, 0, 1, first.Gross, a.DiscountAmount, a.TaxableAmount, a.GstAmount, a.NetAmount);
            Assert.Equal(one.Refund + one.NewNetAmount, a.NetAmount);
            Assert.Equal(one.NewNetAmount, one.NewTaxableAmount + one.NewGstAmount);
            decimal leftSale = Round2(one.NewNetAmount + b.NetAmount);
            Assert.Equal(payable, Round2(one.Refund + leftSale));
            Assert.Equal(leftSale, CouponCalculations.ReportedBilledSale(leftSale, 0m, true));
            AssertDrawer(cash, one.Refund, leftSale);
        }

        private static void AssertBill(
            Bill bill,
            decimal price,
            int qty,
            decimal gst,
            decimal mall,
            decimal reward,
            bool rewardOn,
            decimal manual,
            bool manualRow,
            string kind,
            decimal couponValue,
            bool cash)
        {
            decimal offer = OfferPercent(kind, couponValue);
            decimal shown = ShownPercent(kind, couponValue, mall, manual, manualRow, reward, rewardOn);

            Assert.Equal(shown, bill.ShownPercent);

            if (manualRow)
            {
                decimal salePercent = CouponSaleMath.ClampPercent(manual);
                Assert.Equal(salePercent, bill.ShownPercent);
                Assert.Equal(0m, bill.Coupon);
                Assert.Equal(ExpectedNet(price, salePercent, qty), bill.Payable);
            }
            else if (offer > 0m)
            {
                decimal withReward = CouponSaleMath.CouponLinePercent(offer, rewardOn ? reward : 0m);
                Assert.Equal(withReward, bill.ShownPercent);
                Assert.Equal(0m, bill.Coupon);
                Assert.Equal(ExpectedNet(price, withReward, qty), bill.Payable);
                decimal mallPercent = CouponSaleMath.LinePercent(mall, manual, rewardOn ? reward : 0m, false);
                if (mallPercent != withReward)
                    Assert.NotEqual(ExpectedNet(price, mallPercent, qty), bill.Payable);
            }
            else
            {
                Assert.Equal(
                    CouponSaleMath.LinePercent(mall, manual, rewardOn ? reward : 0m, manualRow),
                    bill.ShownPercent);
                decimal baseNet = ExpectedNet(price, bill.ShownPercent, qty);
                decimal coupon = CouponRupees(kind, couponValue, baseNet);
                Assert.Equal(coupon, bill.Coupon);
                Assert.Equal(Round2(baseNet - coupon), bill.Payable);
            }

            Assert.Equal(bill.Payable, bill.Taxable + bill.Gst);
            Assert.Equal(bill.Payable, bill.Revenue);
            Assert.Equal(bill.Payable, bill.Selling);
            Assert.Equal(bill.Payable, CouponCalculations.Profit(bill.Revenue, bill.Cost) + bill.Cost);
            Assert.Equal(cash ? bill.Payable : 0m, bill.Closing);
            Assert.Equal(bill.Payable, bill.BreakdownGrand);
            Assert.Equal(gst == 0m ? bill.Payable : bill.Taxable, bill.Taxable);
            if (gst == 0m)
                Assert.Equal(0m, bill.Gst);

            Assert.Equal(10 - qty, CouponSaleMath.StockAfterSale(10, qty));
            Assert.Equal(10 - qty + 1, CouponSaleMath.StockAfterReturn(CouponSaleMath.StockAfterSale(10, qty), 1));

            ReturnLineResult returned = ReturnCalculations.ApplyReturn(
                qty, 0, 1, bill.Gross, bill.Discount, bill.Taxable, bill.Gst, bill.Payable);
            Assert.Equal(bill.Payable, Round2(returned.Refund + returned.NewNetAmount));
            Assert.Equal(returned.NewNetAmount, returned.NewTaxableAmount + returned.NewGstAmount);
            decimal preview = ReturnPreview(returned.Refund, bill.Coupon > 0m, bill.Coupon);
            Assert.Equal(returned.Refund, preview);
            if (bill.Coupon > 0m)
            {
                decimal doubleCut = ReturnCalculations.RefundAfterCoupon(
                    returned.Refund,
                    CouponCalculations.CouponShareForUnits(bill.Coupon, qty, 1));
                if (doubleCut != returned.Refund)
                    Assert.NotEqual(doubleCut, preview);
            }

            decimal left = returned.NewNetAmount;
            Assert.Equal(left, CouponCalculations.ReportedBilledSale(left, 0m, true));
            Assert.Equal(left, SellingCalculations.BilledSaleTotal(left));
            AssertDrawer(cash, returned.Refund, left);

            CouponSaleMath.BillOut settled = CouponSaleMath.Settle(
                new[]
                {
                    new CouponSaleMath.LineIn
                    {
                        Price = price,
                        Qty = qty,
                        GstPercent = gst,
                        DiscountPercent = bill.ShownPercent,
                        CostPerUnit = bill.CostPerUnit
                    }
                },
                bill.Coupon > 0m ? "SAVE" : "",
                bill.Coupon,
                cash);
            Assert.Equal(bill.Payable, settled.Payable);
            Assert.Equal(bill.Revenue, settled.RevenueSales);
            Assert.Equal(bill.Closing, settled.ClosingCash);
            Assert.Equal(bill.Payable - bill.Cost, settled.Profit);
        }

        private static void AssertDrawer(bool cash, decimal refund, decimal leftSale)
        {
            decimal sameDay = ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Cash", refund, Today, Today, cash ? "Cash" : "Online");
            decimal nextDay = ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Cash", refund, Today, Today.AddDays(-1), cash ? "Cash" : "Online");
            decimal onlineRefund = ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Online", refund, Today, Today, cash ? "Cash" : "Online");

            if (cash)
            {
                Assert.Equal(0m, sameDay);
                Assert.Equal(-refund, nextDay);
                Assert.Equal(refund, onlineRefund);
                Assert.Equal(leftSale, ClosingCashCalculations.CashBillContribution(leftSale));
                Assert.Equal(500m + leftSale, ClosingCashCalculations.CounterTotal(500m, leftSale));
            }
            else
            {
                Assert.Equal(-refund, sameDay);
                Assert.Equal(-refund, nextDay);
                Assert.Equal(0m, onlineRefund);
                Assert.Equal(500m, ClosingCashCalculations.CounterTotal(500m, 0m));
                Assert.Equal(500m - refund, ClosingCashCalculations.CounterTotal(500m, 0m, 0m, refund));
            }
        }

        private static decimal ReturnPreview(decimal lineRefund, bool couponAllocated, decimal orderCoupon)
        {
            if (couponAllocated)
                return lineRefund;
            if (orderCoupon <= 0m)
                return lineRefund;
            return ReturnCalculations.RefundAfterCoupon(lineRefund, orderCoupon);
        }

        private static Bill CheckOut(
            decimal price,
            int qty,
            decimal gst,
            decimal mall,
            decimal reward,
            bool rewardOn,
            decimal manual,
            bool manualRow,
            string kind,
            decimal couponValue,
            bool cash)
        {
            decimal shown = ShownPercent(kind, couponValue, mall, manual, manualRow, reward, rewardOn);
            Line line = PriceLine(price, qty, gst, shown, Round2(price * 0.4m));
            decimal coupon = manualRow ? 0m : CouponRupees(kind, couponValue, line.Net);
            decimal[] shares = CouponCalculations.AllocateEvenByItem(
                coupon,
                new[] { qty },
                new[] { line.Net });
            CouponCalculations.CouponAdjustedLine adjusted = CouponCalculations.AddCouponToLine(
                line.Discount, line.Taxable, line.Gst, line.Net, shares.Length == 0 ? 0m : shares[0]);

            decimal offer = OfferPercent(kind, couponValue);
            bool replaced = offer > 0m && !manualRow;
            bool manualBreakdown = manualRow;
            decimal auto = manualBreakdown ? 0m : replaced ? offer : mall;
            decimal typed = manualBreakdown ? manual : 0m;
            decimal rewardPart = manualRow || !rewardOn ? 0m : reward;
            ReceiptBillBreakdown.Totals steps = ReceiptBillBreakdown.Build(
                new[]
                {
                    new ReceiptBillBreakdown.Line(price, qty, auto, typed, rewardPart, manualBreakdown)
                },
                coupon);

            decimal payable = adjusted.NetAmount;
            decimal reported = CouponCalculations.ReportedBilledSale(payable, adjusted.CouponShare, true);
            return new Bill
            {
                ShownPercent = shown,
                Gross = line.Gross,
                Discount = adjusted.DiscountAmount,
                Taxable = adjusted.TaxableAmount,
                Gst = adjusted.GstAmount,
                Payable = payable,
                Coupon = adjusted.CouponShare,
                CostPerUnit = line.CostPerUnit,
                Cost = Round2(line.CostPerUnit * qty),
                Revenue = reported,
                Selling = SellingCalculations.BilledSaleTotal(reported),
                Closing = cash ? ClosingCashCalculations.CashBillContribution(reported) : 0m,
                BreakdownGrand = steps.GrandTotal
            };
        }

        private static decimal ShownPercent(
            string kind,
            decimal couponValue,
            decimal mall,
            decimal manual,
            bool manualRow,
            decimal reward,
            bool rewardOn)
        {
            if (manualRow)
                return CouponSaleMath.ClampPercent(manual);
            decimal offer = OfferPercent(kind, couponValue);
            if (offer > 0m)
                return CouponSaleMath.CouponLinePercent(offer, rewardOn ? reward : 0m);
            return CouponSaleMath.LinePercent(mall, manual, rewardOn ? reward : 0m, false);
        }

        private static decimal OfferPercent(string kind, decimal couponValue)
        {
            if (couponValue <= 0m || kind == "none")
                return 0m;
            if (kind == "fixed")
                return CouponSaleMath.CouponOfferPercent("fixed", 0m, couponValue, 1000m);
            return CouponSaleMath.CouponOfferPercent("percent", couponValue, 0m, 0m);
        }

        private static decimal CouponRupees(string kind, decimal couponValue, decimal itemsNet)
        {
            if (OfferPercent(kind, couponValue) > 0m || kind == "none")
                return 0m;
            if (kind == "normal")
                return CouponCalculations.PercentDiscount(couponValue, itemsNet);
            CouponCheckResult check = CouponCalculations.Evaluate(
                "SAVE",
                true,
                Today,
                new DateTime(2026, 10, 1),
                new DateTime(2026, 10, 31),
                true,
                0m,
                couponValue,
                itemsNet,
                0m);
            return check.Applied ? check.AppliedDiscount : 0m;
        }

        private static Line PriceLine(decimal price, int qty, decimal gst, decimal percent, decimal costPerUnit)
        {
            ReturnCalculations.CalculateLineAmounts(
                price, gst, percent, qty,
                out decimal taxable, out decimal gstAmount, out decimal gross, out decimal net);
            return new Line
            {
                Qty = qty,
                Gross = gross,
                Discount = Round2(gross - net),
                Taxable = taxable,
                Gst = gstAmount,
                Net = net,
                CostPerUnit = costPerUnit
            };
        }

        private static decimal ExpectedNet(decimal price, decimal percent, int qty)
        {
            percent = Clamp(percent);
            decimal perUnit = price * percent / 100m;
            return Round2((price - perUnit) * qty);
        }

        private static decimal Clamp(decimal value)
        {
            if (value < 0m)
                return 0m;
            if (value > 100m)
                return 100m;
            return value;
        }

        private static decimal Round2(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        private sealed class Bill
        {
            public decimal ShownPercent;
            public decimal Gross;
            public decimal Discount;
            public decimal Taxable;
            public decimal Gst;
            public decimal Payable;
            public decimal Coupon;
            public decimal CostPerUnit;
            public decimal Cost;
            public decimal Revenue;
            public decimal Selling;
            public decimal Closing;
            public decimal BreakdownGrand;
        }

        private sealed class Line
        {
            public int Qty;
            public decimal Gross;
            public decimal Discount;
            public decimal Taxable;
            public decimal Gst;
            public decimal Net;
            public decimal CostPerUnit;
        }
    }
}
