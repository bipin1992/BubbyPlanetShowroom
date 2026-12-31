using System;
using System.Collections.Generic;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    public class ReturnCalculationsTests
    {
        // ---------- Round2 ----------

        [Theory]
        [InlineData(10.004, 10.00)]
        [InlineData(10.005, 10.01)]
        [InlineData(10.014, 10.01)]
        [InlineData(10.015, 10.02)]
        public void Round2_UsesAwayFromZero(decimal input, decimal expected)
        {
            Assert.Equal(expected, ReturnCalculations.Round2(input));
        }

        // ---------- CalculateLineRefund (UI preview) ----------

        [Fact]
        public void CalculateLineRefund_PartialOfFive_ReturnsOneFifth()
        {
            // qty 5, nothing returned yet, net 500 → return 1 = 100
            decimal refund = ReturnCalculations.CalculateLineRefund(5, 0, 500m, 1);
            Assert.Equal(100.00m, refund);
        }

        [Fact]
        public void CalculateLineRefund_AfterOneAlreadyReturned_UsesRemainingNet()
        {
            // After 1 of 5 returned, remaining net on line is 400 for 4 units
            decimal refund = ReturnCalculations.CalculateLineRefund(5, 1, 400m, 1);
            Assert.Equal(100.00m, refund);
        }

        [Fact]
        public void CalculateLineRefund_ReturnAllRemaining_EqualsFullNet()
        {
            decimal refund = ReturnCalculations.CalculateLineRefund(5, 1, 400m, 4);
            Assert.Equal(400.00m, refund);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void CalculateLineRefund_NonPositiveReturnQty_IsZero(int returnQty)
        {
            Assert.Equal(0m, ReturnCalculations.CalculateLineRefund(5, 0, 500m, returnQty));
        }

        [Fact]
        public void CalculateLineRefund_WhenFullyReturned_IsZero()
        {
            Assert.Equal(0m, ReturnCalculations.CalculateLineRefund(5, 5, 0m, 1));
        }

        [Fact]
        public void CalculateLineRefund_ExceedsRemaining_IsZero()
        {
            Assert.Equal(0m, ReturnCalculations.CalculateLineRefund(5, 0, 500m, 6));
        }

        [Fact]
        public void CalculateLineRefund_UnevenDivision_RoundsToTwoDecimals()
        {
            // 100 / 3 * 1 = 33.333... → 33.33
            decimal refund = ReturnCalculations.CalculateLineRefund(3, 0, 100m, 1);
            Assert.Equal(33.33m, refund);
        }

        // ---------- CanReturn / RemainingQty ----------

        [Theory]
        [InlineData(5, 0, 1, true)]
        [InlineData(5, 1, 4, true)]
        [InlineData(5, 1, 5, false)]
        [InlineData(5, 5, 1, false)]
        [InlineData(5, 0, 0, false)]
        public void CanReturn_ValidatesAgainstRemaining(int qty, int returned, int returnNow, bool expected)
        {
            Assert.Equal(expected, ReturnCalculations.CanReturn(qty, returned, returnNow));
        }

        [Theory]
        [InlineData(5, 0, 5)]
        [InlineData(5, 1, 4)]
        [InlineData(5, 5, 0)]
        [InlineData(5, 6, 0)]
        public void RemainingQty_NeverNegative(int qty, int returned, int expected)
        {
            Assert.Equal(expected, ReturnCalculations.RemainingQty(qty, returned));
        }

        // ---------- ApplyReturn: single partial ----------

        [Fact]
        public void ApplyReturn_OneOfFive_RefundAndRemainingSplitCorrectly()
        {
            var result = ReturnCalculations.ApplyReturn(
                qty: 5,
                returnedAlready: 0,
                returnNow: 1,
                grossAmount: 500m,
                discountAmount: 50m,
                taxableAmount: 450m,
                gstAmount: 81m,
                netAmount: 531m);

            Assert.Equal(1, result.NewReturnQty);
            Assert.Equal(4, result.NewRemainingQty);
            Assert.Equal(106.20m, result.Refund);          // 531/5
            Assert.Equal(424.80m, result.NewNetAmount);    // 531 - 106.20
            Assert.Equal(400.00m, result.NewGrossAmount);  // 500/5*4
            Assert.Equal(40.00m, result.NewDiscountAmount);
            Assert.Equal(360.00m, result.NewTaxableAmount);
            Assert.Equal(64.80m, result.NewGstAmount);     // residual of net - taxable
            Assert.Equal(531m, result.Refund + result.NewNetAmount);
            Assert.Equal(result.NewNetAmount, result.NewTaxableAmount + result.NewGstAmount);
        }

        [Fact]
        public void ApplyReturn_FullReturn_LeavesZeroAmounts()
        {
            var result = ReturnCalculations.ApplyReturn(
                qty: 5,
                returnedAlready: 0,
                returnNow: 5,
                grossAmount: 500m,
                discountAmount: 50m,
                taxableAmount: 450m,
                gstAmount: 81m,
                netAmount: 531m);

            Assert.Equal(5, result.NewReturnQty);
            Assert.Equal(0, result.NewRemainingQty);
            Assert.Equal(531.00m, result.Refund);
            Assert.Equal(0.00m, result.NewNetAmount);
            Assert.Equal(0.00m, result.NewGrossAmount);
            Assert.Equal(0.00m, result.NewDiscountAmount);
            Assert.Equal(0.00m, result.NewTaxableAmount);
            Assert.Equal(0.00m, result.NewGstAmount);
        }

        [Fact]
        public void ApplyReturn_ExceedsQty_Throws()
        {
            Assert.Throws<InvalidOperationException>(() =>
                ReturnCalculations.ApplyReturn(5, 0, 6, 500m, 0m, 500m, 0m, 500m));
        }

        // ---------- Successive partial returns (the real UI scenario) ----------

        [Fact]
        public void SuccessiveReturns_FiveUnits_OneThenOneThenThree_PreserveOriginalNet()
        {
            decimal originalNet = 500m;
            decimal originalGross = 500m;
            decimal originalDiscount = 0m;
            decimal originalTaxable = 500m;
            decimal originalGst = 0m;

            // Return 1 of 5
            var r1 = ReturnCalculations.ApplyReturn(5, 0, 1, originalGross, originalDiscount, originalTaxable, originalGst, originalNet);
            Assert.Equal(100.00m, r1.Refund);
            Assert.Equal(400.00m, r1.NewNetAmount);

            // Search again / return another 1 of remaining 4 (line now holds remaining amounts)
            var r2 = ReturnCalculations.ApplyReturn(5, r1.NewReturnQty, 1, r1.NewGrossAmount, r1.NewDiscountAmount, r1.NewTaxableAmount, r1.NewGstAmount, r1.NewNetAmount);
            Assert.Equal(100.00m, r2.Refund);
            Assert.Equal(300.00m, r2.NewNetAmount);

            // Return last 3
            var r3 = ReturnCalculations.ApplyReturn(5, r2.NewReturnQty, 3, r2.NewGrossAmount, r2.NewDiscountAmount, r2.NewTaxableAmount, r2.NewGstAmount, r2.NewNetAmount);
            Assert.Equal(300.00m, r3.Refund);
            Assert.Equal(0.00m, r3.NewNetAmount);
            Assert.Equal(5, r3.NewReturnQty);

            decimal totalRefunded = r1.Refund + r2.Refund + r3.Refund;
            Assert.Equal(originalNet, totalRefunded);
        }

        [Fact]
        public void SuccessiveReturns_WithGst_TotalRefundPlusRemainingEqualsOriginal()
        {
            decimal originalNet = 1180m; // e.g. 1000 + 18% GST
            decimal originalGross = 1000m;
            decimal originalDiscount = 0m;
            decimal originalTaxable = 1000m;
            decimal originalGst = 180m;
            int qty = 5;

            decimal refunded = 0m;
            int returned = 0;
            decimal gross = originalGross;
            decimal discount = originalDiscount;
            decimal taxable = originalTaxable;
            decimal gst = originalGst;
            decimal net = originalNet;

            // return 1, then 2, then 2
            int[] steps = { 1, 2, 2 };
            foreach (int step in steps)
            {
                var r = ReturnCalculations.ApplyReturn(qty, returned, step, gross, discount, taxable, gst, net);
                refunded += r.Refund;
                returned = r.NewReturnQty;
                gross = r.NewGrossAmount;
                discount = r.NewDiscountAmount;
                taxable = r.NewTaxableAmount;
                gst = r.NewGstAmount;
                net = r.NewNetAmount;
            }

            Assert.Equal(5, returned);
            Assert.Equal(0.00m, net);
            Assert.Equal(originalNet, refunded);
            Assert.Equal(0.00m, gst);
            Assert.Equal(0.00m, taxable);
            Assert.Equal(0.00m, gross);
        }

        [Fact]
        public void SuccessiveReturns_UnevenAmounts_StayWithinOnePaisaOfOriginal()
        {
            // Classic awkward split: 100 net across 3 units
            decimal originalNet = 100m;
            int qty = 3;

            var r1 = ReturnCalculations.ApplyReturn(qty, 0, 1, 100m, 0m, 100m, 0m, originalNet);
            var r2 = ReturnCalculations.ApplyReturn(qty, r1.NewReturnQty, 1, r1.NewGrossAmount, r1.NewDiscountAmount, r1.NewTaxableAmount, r1.NewGstAmount, r1.NewNetAmount);
            var r3 = ReturnCalculations.ApplyReturn(qty, r2.NewReturnQty, 1, r2.NewGrossAmount, r2.NewDiscountAmount, r2.NewTaxableAmount, r2.NewGstAmount, r2.NewNetAmount);

            decimal totalRefunded = r1.Refund + r2.Refund + r3.Refund;

            // Each step rounds; final remaining must be 0 and total refund must match original
            Assert.Equal(0.00m, r3.NewNetAmount);
            Assert.Equal(originalNet, totalRefunded);
        }

        [Fact]
        public void UiPreviewMatchesProcessRefund_AfterPartialReturn()
        {
            // First process return of 1/5
            var processed = ReturnCalculations.ApplyReturn(5, 0, 1, 500m, 0m, 500m, 0m, 500m);

            // UI preview when user enters Return Qty = 2 on reloaded row
            decimal preview = ReturnCalculations.CalculateLineRefund(
                qty: 5,
                returned: processed.NewReturnQty,
                netAmount: processed.NewNetAmount,
                returnQty: 2);

            var secondProcess = ReturnCalculations.ApplyReturn(
                5,
                processed.NewReturnQty,
                2,
                processed.NewGrossAmount,
                processed.NewDiscountAmount,
                processed.NewTaxableAmount,
                processed.NewGstAmount,
                processed.NewNetAmount);

            Assert.Equal(secondProcess.Refund, preview);
        }

        // ---------- Multi-line order totals ----------

        [Fact]
        public void MultiLineOrder_PartialReturns_OrderTotalsEqualSumOfLineNets()
        {
            // Line A: qty 5 net 500 → return 1
            var a = ReturnCalculations.ApplyReturn(5, 0, 1, 500m, 0m, 500m, 0m, 500m);
            // Line B: qty 2 net 200 → return 1
            var b = ReturnCalculations.ApplyReturn(2, 0, 1, 200m, 0m, 200m, 0m, 200m);

            decimal orderNetAfter = a.NewNetAmount + b.NewNetAmount;
            decimal totalRefund = a.Refund + b.Refund;

            Assert.Equal(400.00m, a.NewNetAmount);
            Assert.Equal(100.00m, b.NewNetAmount);
            Assert.Equal(500.00m, orderNetAfter);
            Assert.Equal(200.00m, totalRefund);
            Assert.Equal(700.00m, orderNetAfter + totalRefund); // original 500+200
        }

        [Fact]
        public void DiscountedLine_PartialReturn_PreservesDiscountProportion()
        {
            // Sold 4 @ gross 400, discount 40, taxable 360, gst 64.80, net 424.80
            var result = ReturnCalculations.ApplyReturn(
                qty: 4,
                returnedAlready: 0,
                returnNow: 1,
                grossAmount: 400m,
                discountAmount: 40m,
                taxableAmount: 360m,
                gstAmount: 64.80m,
                netAmount: 424.80m);

            Assert.Equal(106.20m, result.Refund);
            Assert.Equal(318.60m, result.NewNetAmount);
            Assert.Equal(30.00m, result.NewDiscountAmount);
            Assert.Equal(270.00m, result.NewTaxableAmount);
            Assert.Equal(48.60m, result.NewGstAmount);
            Assert.Equal(424.80m, result.Refund + result.NewNetAmount);
        }

        [Fact]
        public void ApplyReturn_DoesNotInflateNet_AcrossAnyStepOfFive()
        {
            decimal original = 999.99m;
            decimal gross = 999.99m;
            decimal discount = 0m;
            decimal taxable = 999.99m;
            decimal gst = 0m;
            decimal net = original;
            int returned = 0;
            decimal refunded = 0m;

            for (int i = 0; i < 5; i++)
            {
                var r = ReturnCalculations.ApplyReturn(5, returned, 1, gross, discount, taxable, gst, net);
                refunded += r.Refund;
                returned = r.NewReturnQty;
                gross = r.NewGrossAmount;
                discount = r.NewDiscountAmount;
                taxable = r.NewTaxableAmount;
                gst = r.NewGstAmount;
                net = r.NewNetAmount;

                // At every step: refunded so far + remaining net == original (within rounding of completed steps)
                Assert.True(refunded + net <= original + 0.05m,
                    $"Step {i + 1}: refunded+remaining ({refunded + net}) exceeded original {original}");
            }

            Assert.Equal(0.00m, net);
            Assert.Equal(original, refunded);
        }

        // ---------- Fresh bill → multiple return visits ----------

        [Fact]
        public void FreshBill_ThreeVisits_MultiLine_TotalRefundEqualsOriginalBill()
        {
            // Line0: 5 × 200 @12% GST
            ReturnCalculations.CalculateLineAmounts(200m, 12m, 0m, 5, out var t0, out var g0, out var gr0, out var n0);
            // Line1: 2 × 450 @18% GST, 10% disc
            ReturnCalculations.CalculateLineAmounts(450m, 18m, 10m, 2, out var t1, out var g1, out var gr1, out var n1);
            // Line2: 3 × 99.99 @5% GST
            ReturnCalculations.CalculateLineAmounts(99.99m, 5m, 0m, 3, out var t2, out var g2, out var gr2, out var n2);

            var lines = new[]
            {
                new LineState(5, gr0, ReturnCalculations.Round2(gr0 - n0), t0, g0, n0, 0),
                new LineState(2, gr1, ReturnCalculations.Round2(gr1 - n1), t1, g1, n1, 0),
                new LineState(3, gr2, ReturnCalculations.Round2(gr2 - n2), t2, g2, n2, 0),
            };

            decimal originalBill = n0 + n1 + n2;
            decimal totalRefund = 0m;

            // Visit 1: return 2 from L0, 1 from L1
            totalRefund += ApplyVisit(lines, new[] { (0, 2), (1, 1) });
            AssertBillInvariant(lines, originalBill, totalRefund);

            // Visit 2: return 1 from L0, 2 from L2
            totalRefund += ApplyVisit(lines, new[] { (0, 1), (2, 2) });
            AssertBillInvariant(lines, originalBill, totalRefund);

            // Visit 3: finish remaining
            totalRefund += ApplyVisit(lines, new[] { (0, 2), (1, 1), (2, 1) });
            AssertBillInvariant(lines, originalBill, totalRefund);

            Assert.Equal(0.00m, lines[0].Net + lines[1].Net + lines[2].Net);
            Assert.Equal(originalBill, totalRefund);
            Assert.Equal(5, lines[0].Returned);
            Assert.Equal(2, lines[1].Returned);
            Assert.Equal(3, lines[2].Returned);
        }

        [Fact]
        public void PartialReturns_TaxablePlusGstAlwaysEqualsNet()
        {
            ReturnCalculations.CalculateLineAmounts(500m, 12m, 10m, 4, out var taxable, out var gst, out var gross, out var net);
            decimal disc = ReturnCalculations.Round2(gross - net);
            int returned = 0;

            foreach (int step in new[] { 1, 1, 2 })
            {
                var r = ReturnCalculations.ApplyReturn(4, returned, step, gross, disc, taxable, gst, net);
                returned = r.NewReturnQty;
                gross = r.NewGrossAmount;
                disc = r.NewDiscountAmount;
                taxable = r.NewTaxableAmount;
                gst = r.NewGstAmount;
                net = r.NewNetAmount;

                Assert.Equal(net, ReturnCalculations.Round2(taxable + gst));
            }

            Assert.Equal(0.00m, net);
        }

        [Fact]
        public void AwkwardSevenUnits_EachStep_NoTaxNetMismatch_AndFullRefund()
        {
            ReturnCalculations.CalculateLineAmounts(999.99m, 5m, 7.5m, 7, out var taxable, out var gst, out var gross, out var net);
            decimal disc = ReturnCalculations.Round2(gross - net);
            decimal original = net;
            decimal refunded = 0m;
            int returned = 0;

            for (int i = 0; i < 7; i++)
            {
                decimal preview = ReturnCalculations.CalculateLineRefund(7, returned, net, 1);
                var r = ReturnCalculations.ApplyReturn(7, returned, 1, gross, disc, taxable, gst, net);
                Assert.Equal(preview, r.Refund);

                refunded += r.Refund;
                returned = r.NewReturnQty;
                gross = r.NewGrossAmount;
                disc = r.NewDiscountAmount;
                taxable = r.NewTaxableAmount;
                gst = r.NewGstAmount;
                net = r.NewNetAmount;

                Assert.Equal(net, ReturnCalculations.Round2(taxable + gst));
                Assert.Equal(original, ReturnCalculations.Round2(refunded + net));
            }

            Assert.Equal(0.00m, net);
            Assert.Equal(original, refunded);
        }

        [Fact]
        public void CouponReturn_FullBill_RefundsPaidAmountNotItemNets()
        {
            // Items 2000, coupon 100, customer paid 1900.
            decimal[] shares = ReturnCalculations.AllocateCouponShares(100m, 2000m, new[] { 2000m });
            Assert.Equal(100.00m, shares[0]);
            Assert.Equal(1900.00m, ReturnCalculations.RefundAfterCoupon(2000m, shares[0]));
        }

        [Fact]
        public void CouponReturn_HalfBill_TakesHalfCoupon()
        {
            decimal[] shares = ReturnCalculations.AllocateCouponShares(100m, 2000m, new[] { 1000m });
            Assert.Equal(50.00m, shares[0]);
            Assert.Equal(950.00m, ReturnCalculations.RefundAfterCoupon(1000m, shares[0]));
            Assert.Equal(50.00m, ReturnCalculations.RemainingCouponAfterReturn(100m, shares[0]));
        }

        [Fact]
        public void CouponReturn_TwoVisits_TotalRefundEqualsAmountPaid()
        {
            decimal remainingCoupon = 100m;
            decimal remainingItems = 2000m;

            decimal[] first = ReturnCalculations.AllocateCouponShares(remainingCoupon, remainingItems, new[] { 1000m });
            decimal refund1 = ReturnCalculations.RefundAfterCoupon(1000m, first[0]);
            remainingCoupon = ReturnCalculations.RemainingCouponAfterReturn(remainingCoupon, first[0]);
            remainingItems = 1000m;

            decimal[] second = ReturnCalculations.AllocateCouponShares(remainingCoupon, remainingItems, new[] { 1000m });
            decimal refund2 = ReturnCalculations.RefundAfterCoupon(1000m, second[0]);

            Assert.Equal(950.00m, refund1);
            Assert.Equal(950.00m, refund2);
            Assert.Equal(1900.00m, refund1 + refund2);
            Assert.Equal(0.00m, ReturnCalculations.RemainingCouponAfterReturn(remainingCoupon, second[0]));
        }

        [Fact]
        public void CouponReturn_TwoLinesSameVisit_SharesSumToCoupon()
        {
            decimal[] shares = ReturnCalculations.AllocateCouponShares(100m, 2000m, new[] { 1200m, 800m });
            Assert.Equal(100.00m, ReturnCalculations.Round2(shares[0] + shares[1]));
            Assert.Equal(1900.00m,
                ReturnCalculations.RefundAfterCoupon(1200m, shares[0]) +
                ReturnCalculations.RefundAfterCoupon(800m, shares[1]));
        }

        [Fact]
        public void CouponExchange_SameLineNet_NoExtra_CouponStaysOnBill()
        {
            decimal returnedNet = 439.12m;
            decimal newNet = 439.12m;
            var ex = ReturnCalculations.CalculateExchange(returnedNet, newNet);
            Assert.Equal(0.00m, ex.BalanceDue);
            Assert.True(ex.MeetsEqualOrMoreRule);

            decimal remainingItems = 2195.60m - returnedNet + newNet;
            Assert.Equal(2195.60m, remainingItems);
            Assert.Equal(100.00m, ReturnCalculations.CouponOnRemainingBill(100m, remainingItems));
        }

        [Fact]
        public void CouponExchange_DearerItem_PaysDifference_CouponStays()
        {
            var ex = ReturnCalculations.CalculateExchange(439.12m, 500m);
            Assert.Equal(60.88m, ex.BalanceDue);

            decimal remainingItems = 1756.48m + 500m;
            Assert.Equal(100.00m, ReturnCalculations.CouponOnRemainingBill(100m, remainingItems));
            Assert.Equal(2156.48m, remainingItems - 100m);
        }

        [Fact]
        public void CouponOnRemainingBill_ClampsToRemainingNets()
        {
            Assert.Equal(50.00m, ReturnCalculations.CouponOnRemainingBill(100m, 50m));
            Assert.Equal(0.00m, ReturnCalculations.CouponOnRemainingBill(100m, 0m));
        }

        [Fact]
        public void MultiQty_FiveHoodies_ReturnTwoThenThree_RefundsExactlyAmountPaid()
        {
            ReturnCalculations.CalculateLineAmounts(499m, 0m, 12m, 5, out _, out _, out _, out decimal net);
            Assert.Equal(2195.60m, net);

            var bill = CouponBill.Open(100m, net);
            Assert.Equal(2095.60m, bill.Paid);

            decimal refund1 = bill.CashReturn(net / 5m * 2m); // 2 of 5
            decimal refund2 = bill.CashReturn(bill.RemainingItems); // leftover 3

            Assert.Equal(2095.60m, ReturnCalculations.Round2(refund1 + refund2));
            Assert.Equal(0.00m, bill.RemainingItems);
            Assert.Equal(0.00m, bill.Coupon);
            bill.AssertBalanced();
        }

        [Fact]
        public void MultiItem_ReturnTwoDifferentLinesSameVisit_CouponSplitsAndBalanceHolds()
        {
            var bill = CouponBill.Open(100m, 1200m, 800m, 400m);
            Assert.Equal(2400.00m, bill.RemainingItems);
            Assert.Equal(2300.00m, bill.Paid);

            decimal refund = bill.CashReturn(1200m, 400m); // first + third lines
            Assert.Equal(800.00m, bill.RemainingItems);
            Assert.Equal(2300.00m, ReturnCalculations.Round2(refund + bill.RemainingPayable));
            bill.AssertBalanced();

            decimal rest = bill.CashReturn(bill.RemainingItems);
            Assert.Equal(2300.00m, ReturnCalculations.Round2(refund + rest));
            Assert.Equal(0.00m, bill.Coupon);
            bill.AssertBalanced();
        }

        [Fact]
        public void MultiQty_PartialThenPartial_EachPieceTakesProportionalCoupon()
        {
            // 3 balls @ 49.50, coupon 40, paid 108.50
            ReturnCalculations.CalculateLineAmounts(55m, 0m, 10m, 3, out _, out _, out _, out decimal net);
            Assert.Equal(148.50m, net);

            var bill = CouponBill.Open(40m, net);
            Assert.Equal(108.50m, bill.Paid);

            decimal unit = ReturnCalculations.Round2(net / 3m);
            decimal r1 = bill.CashReturn(unit);
            decimal r2 = bill.CashReturn(unit);
            decimal r3 = bill.CashReturn(bill.RemainingItems);

            Assert.Equal(108.50m, ReturnCalculations.Round2(r1 + r2 + r3));
            bill.AssertBalanced();
        }

        [Fact]
        public void MultiItemMultiQty_ExchangeTwoOfFive_AddTwoNew_CollectExtra_CouponStays()
        {
            ReturnCalculations.CalculateLineAmounts(499m, 0m, 12m, 5, out _, out _, out _, out decimal hoodieNet);
            decimal returnTwo = ReturnCalculations.Round2(hoodieNet / 5m * 2m);

            var bill = CouponBill.Open(100m, hoodieNet); // 2195.60, paid 2095.60

            var even = bill.Exchange(new[] { returnTwo }, returnTwo);
            Assert.True(even.MeetsEqualOrMoreRule);
            Assert.Equal(0.00m, even.BalanceDue);
            Assert.Equal(100.00m, bill.Coupon);
            Assert.Equal(hoodieNet, bill.RemainingItems);
            bill.AssertBalanced();

            var extraBill = CouponBill.Open(100m, hoodieNet);
            decimal newItems = 1000m;
            var extra = extraBill.Exchange(new[] { returnTwo }, newItems);
            Assert.Equal(ReturnCalculations.Round2(newItems - returnTwo), extra.BalanceDue);
            Assert.Equal(100.00m, extraBill.Coupon);
            extraBill.AssertBalanced();
        }

        [Fact]
        public void MultiLine_ExchangeOneLineKeepOthers_CouponStaysOnWholeBill()
        {
            var bill = CouponBill.Open(100m, 1000m, 600m, 400m);
            decimal paid = bill.Paid; // 1900

            var ex = bill.Exchange(new[] { 600m }, 600m); // even swap middle line
            Assert.Equal(0.00m, ex.BalanceDue);
            Assert.Equal(100.00m, bill.Coupon);
            Assert.Equal(2000.00m, bill.RemainingItems);
            Assert.Equal(paid, bill.RemainingPayable);
            bill.AssertBalanced();
        }

        [Fact]
        public void MultiQty_ReturnAllRemainingInLastVisit_TakesLeftoverCouponPaisa()
        {
            var bill = CouponBill.Open(100m, 333.33m, 333.33m, 333.34m);
            Assert.Equal(1000.00m, bill.RemainingItems);
            Assert.Equal(900.00m, bill.Paid);

            decimal r1 = bill.CashReturn(333.33m);
            decimal r2 = bill.CashReturn(333.33m);
            decimal r3 = bill.CashReturn(bill.RemainingItems);

            Assert.Equal(900.00m, ReturnCalculations.Round2(r1 + r2 + r3));
            Assert.Equal(0.00m, bill.Coupon);
            Assert.Equal(0.00m, bill.RemainingItems);
            bill.AssertBalanced();
        }

        [Theory]
        [InlineData(500, 500, 0, 0, true)]
        [InlineData(500, 600, 100, 0, true)]
        [InlineData(500, 499.99, 0, 0.01, false)]
        public void Exchange_EqualOrMoreRule(decimal ret, decimal neu, decimal balance, decimal shortfall, bool ok)
        {
            var ex = ReturnCalculations.CalculateExchange(ret, neu);
            Assert.Equal(balance, ex.BalanceDue);
            Assert.Equal(shortfall, ex.Shortfall);
            Assert.Equal(ok, ex.MeetsEqualOrMoreRule);
        }

        [Fact]
        public void T99Return_T399Exchange_15Percent_ExtraIs255()
        {
            ReturnCalculations.CalculateLineAmounts(99m, 0m, 15m, 1, out _, out _, out _, out decimal t99Net);
            ReturnCalculations.CalculateLineAmounts(399m, 0m, 15m, 1, out _, out _, out _, out decimal t399Net);

            Assert.Equal(84.15m, t99Net);
            Assert.Equal(339.15m, t399Net);

            var exchange = ReturnCalculations.CalculateExchange(t99Net, t399Net);
            Assert.Equal(255.00m, exchange.BalanceDue);
            Assert.True(exchange.MeetsEqualOrMoreRule);
        }

        [Fact]
        public void Order1211_Shoes199ToCrocs299_15Percent_ExtraIs85()
        {
            ReturnCalculations.CalculateLineAmounts(199m, 0m, 15m, 1, out _, out _, out _, out decimal shoesNet);
            ReturnCalculations.CalculateLineAmounts(299m, 0m, 15m, 1, out _, out _, out _, out decimal crocsNet);

            Assert.Equal(169.15m, shoesNet);
            Assert.Equal(254.15m, crocsNet);

            var exchange = ReturnCalculations.CalculateExchange(shoesNet, crocsNet);
            Assert.Equal(85.00m, exchange.BalanceDue);
            Assert.True(exchange.MeetsEqualOrMoreRule);
        }

        [Fact]
        public void ExchangeThenReturnExchangeLine_PreservesValues()
        {
            // Original line partially returned
            var sold = ReturnCalculations.ApplyReturn(3, 0, 1, 300m, 0m, 300m, 0m, 300m);
            Assert.Equal(100.00m, sold.Refund);
            Assert.Equal(200.00m, sold.NewNetAmount);

            // Exchange adds new line net 150 (equal-or-more vs return 100)
            var ex = ReturnCalculations.CalculateExchange(sold.Refund, 150m);
            Assert.True(ex.MeetsEqualOrMoreRule);
            Assert.Equal(50.00m, ex.BalanceDue);

            // Later visit: return the exchange item fully
            var back = ReturnCalculations.ApplyReturn(1, 0, 1, 150m, 0m, 150m, 0m, 150m);
            Assert.Equal(150.00m, back.Refund);
            Assert.Equal(0.00m, back.NewNetAmount);
        }

        private sealed class LineState
        {
            public LineState(int qty, decimal gross, decimal disc, decimal taxable, decimal gst, decimal net, int returned)
            {
                Qty = qty;
                Gross = gross;
                Disc = disc;
                Taxable = taxable;
                Gst = gst;
                Net = net;
                Returned = returned;
            }

            public int Qty { get; }
            public decimal Gross { get; set; }
            public decimal Disc { get; set; }
            public decimal Taxable { get; set; }
            public decimal Gst { get; set; }
            public decimal Net { get; set; }
            public int Returned { get; set; }
        }

        private static decimal ApplyVisit(LineState[] lines, (int Index, int Qty)[] returns)
        {
            decimal visitRefund = 0m;
            foreach ((int index, int qty) in returns)
            {
                LineState line = lines[index];
                var r = ReturnCalculations.ApplyReturn(
                    line.Qty, line.Returned, qty,
                    line.Gross, line.Disc, line.Taxable, line.Gst, line.Net);

                visitRefund += r.Refund;
                line.Returned = r.NewReturnQty;
                line.Gross = r.NewGrossAmount;
                line.Disc = r.NewDiscountAmount;
                line.Taxable = r.NewTaxableAmount;
                line.Gst = r.NewGstAmount;
                line.Net = r.NewNetAmount;

                Assert.Equal(line.Net, ReturnCalculations.Round2(line.Taxable + line.Gst));
            }

            return visitRefund;
        }

        private static void AssertBillInvariant(LineState[] lines, decimal originalBill, decimal totalRefund)
        {
            decimal remaining = 0m;
            decimal orderSubtotal = 0m;
            decimal orderTax = 0m;
            decimal orderGrand = 0m;
            foreach (LineState line in lines)
            {
                remaining += line.Net;
                orderSubtotal += line.Taxable;
                orderTax += line.Gst;
                orderGrand += line.Net;
            }

            Assert.Equal(originalBill, ReturnCalculations.Round2(totalRefund + remaining));
            Assert.Equal(ReturnCalculations.Round2(orderGrand), ReturnCalculations.Round2(orderSubtotal + orderTax));
        }

        /// <summary>
        /// Mirrors Return.cs coupon cash-return / exchange math for multi-line bills.
        /// Invariant: originalPaid + collected = remainingPayable + cashRefunded.
        /// </summary>
        private sealed class CouponBill
        {
            private readonly List<decimal> _lineNets = new();

            public decimal Coupon { get; private set; }
            public decimal Paid { get; }
            public decimal CashRefunded { get; private set; }
            public decimal Collected { get; private set; }
            public decimal RemainingItems
            {
                get
                {
                    decimal total = 0;
                    foreach (decimal net in _lineNets)
                        total += net;
                    return ReturnCalculations.Round2(total);
                }
            }
            public decimal RemainingPayable =>
                CouponCalculations.PayableAfterCoupon(RemainingItems, Coupon);

            public static CouponBill Open(decimal coupon, params decimal[] lineNets)
            {
                return new CouponBill(coupon, lineNets);
            }

            private CouponBill(decimal coupon, decimal[] lineNets)
            {
                foreach (decimal net in lineNets)
                    _lineNets.Add(ReturnCalculations.Round2(net));
                Coupon = ReturnCalculations.CouponOnRemainingBill(coupon, RemainingItems);
                Paid = RemainingPayable;
            }

            public decimal CashReturn(params decimal[] returnedNets)
            {
                decimal remainingItemsBefore = RemainingItems;
                decimal[] shares = ReturnCalculations.AllocateCouponShares(
                    Coupon, remainingItemsBefore, returnedNets);
                decimal couponReturned = 0;
                decimal lineRefund = 0;
                for (int i = 0; i < returnedNets.Length; i++)
                {
                    lineRefund += returnedNets[i];
                    couponReturned += shares[i];
                    SubtractReturnedNet(returnedNets[i]);
                }
                couponReturned = ReturnCalculations.Round2(couponReturned);
                decimal cash = ReturnCalculations.RefundAfterCoupon(lineRefund, couponReturned);
                Coupon = ReturnCalculations.RemainingCouponAfterReturn(Coupon, couponReturned);
                Coupon = ReturnCalculations.CouponOnRemainingBill(Coupon, RemainingItems);
                CashRefunded = ReturnCalculations.Round2(CashRefunded + cash);
                return cash;
            }

            public ExchangeSummary Exchange(decimal[] returnedNets, decimal newItemsNet)
            {
                decimal returnValue = 0;
                foreach (decimal net in returnedNets)
                {
                    returnValue += net;
                    SubtractReturnedNet(net);
                }
                returnValue = ReturnCalculations.Round2(returnValue);
                newItemsNet = ReturnCalculations.Round2(newItemsNet);
                var ex = ReturnCalculations.CalculateExchange(returnValue, newItemsNet);
                if (!ex.MeetsEqualOrMoreRule)
                    throw new InvalidOperationException("Exchange blocked: new items < return value.");

                _lineNets.Add(newItemsNet);
                Coupon = ReturnCalculations.CouponOnRemainingBill(Coupon, RemainingItems);
                Collected = ReturnCalculations.Round2(Collected + ex.BalanceDue);
                return ex;
            }

            public void AssertBalanced()
            {
                Assert.Equal(
                    ReturnCalculations.Round2(Paid + Collected),
                    ReturnCalculations.Round2(RemainingPayable + CashRefunded));
            }

            private void SubtractReturnedNet(decimal returnedNet)
            {
                returnedNet = ReturnCalculations.Round2(returnedNet);
                int exact = -1;
                for (int i = 0; i < _lineNets.Count; i++)
                {
                    if (Math.Abs(_lineNets[i] - returnedNet) <= 0.009m && _lineNets[i] > 0)
                    {
                        exact = i;
                        break;
                    }
                }
                if (exact >= 0)
                {
                    _lineNets[exact] = 0;
                    return;
                }

                for (int i = 0; i < _lineNets.Count; i++)
                {
                    if (_lineNets[i] + 0.009m >= returnedNet && _lineNets[i] > 0)
                    {
                        _lineNets[i] = ReturnCalculations.Round2(_lineNets[i] - returnedNet);
                        if (_lineNets[i] < 0)
                            _lineNets[i] = 0;
                        return;
                    }
                }

                throw new InvalidOperationException("Returned net not found on remaining lines.");
            }
        }

        [Fact]
        public void ReturnedPiecesValue_Partial_SplitsRemainingNet()
        {
            // 2 of 5 returned, ₹300 still on the 3 left → returned pieces are ₹200
            decimal value = ReturnCalculations.ReturnedPiecesValue(100m, 0m, 0m, 5, 2, 300m);
            Assert.Equal(200.00m, value);
        }

        [Fact]
        public void ReturnedPiecesValue_FullReturn_RebuildsFromPriceAndDiscount()
        {
            // Line amounts are zero after a full return. 249 at 40% = 149.40
            decimal value = ReturnCalculations.ReturnedPiecesValue(249m, 0m, 40m, 1, 1, 0m);
            Assert.Equal(149.40m, value);
        }

        [Fact]
        public void ExchangeTakenValue_UsesRemainingNetWhenNothingReturned()
        {
            decimal value = ReturnCalculations.ExchangeTakenValue(199m, 0m, 10m, 1, 0, 179.10m);
            Assert.Equal(179.10m, value);
        }

        [Fact]
        public void ExchangeTakenValue_RebuildsWhenTheExchangeItemWasFullyReturned()
        {
            decimal value = ReturnCalculations.ExchangeTakenValue(249m, 0m, 10m, 1, 1, 0m);
            Assert.Equal(224.10m, value);
        }

        [Fact]
        public void EligibleRewardPurchase_AddsPreviousBillsAndThisBill()
        {
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(8000m, 3000m);
            Assert.Equal(11000.00m, eligible);
        }

        [Fact]
        public void EligibleRewardPurchase_SubtractsTheReturn()
        {
            // ₹9,700 still open, ₹600 of new items, ₹2,000 walking back.
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(9700m, 600m, 2000m);
            Assert.Equal(8300.00m, eligible);
        }

        [Fact]
        public void EligibleRewardPurchase_ReturnCanWipeTheOpenTotal()
        {
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(500m, 0m, 8000m);
            Assert.Equal(0.00m, eligible);
        }

        [Fact]
        public void EligibleRewardPurchase_EarlierReturnStaysAgainstTheNextBill()
        {
            // A previous return was bigger than the bills still open for reward.
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(-7500m, 10000m);
            Assert.Equal(2500.00m, eligible);
            Assert.Equal(0.00m, ReturnCalculations.EligibleRewardPurchase(-8000m, 1500m));
        }

        [Fact]
        public void RewardLevelAfterRedeem_KeepsWhatIsAboveTheSlab()
        {
            // ₹9,700 open, ₹2,000 returned, ₹4,000 added, slab ₹10,000.
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(9700m, 4000m, 2000m);
            Assert.Equal(11700.00m, eligible);
            Assert.Equal(1700.00m, ReturnCalculations.RewardLevelAfterRedeem(eligible, 10000m));
            Assert.Equal(0.00m, ReturnCalculations.RewardLevelAfterRedeem(10000m, 10000m));
            Assert.Equal(0.00m, ReturnCalculations.RewardLevelAfterRedeem(8000m, 10000m));
        }

        [Fact]
        public void RewardLevelAfterRedeem_DropsTheUnpaidRewardDiscount()
        {
            // 5% of ₹4,000 is ₹200. That discount must not sit in the next level.
            Assert.Equal(1500.00m, ReturnCalculations.RewardLevelAfterRedeem(11700m, 10000m, 200m));
            Assert.Equal(0.00m, ReturnCalculations.RewardLevelAfterRedeem(10100m, 10000m, 200m));
        }

        [Fact]
        public void StoredRewardBalance_ReturnIsRemovedOnceAndNotAgainOnTheNextBill()
        {
            decimal after = ReturnCalculations.StoredRewardBalance(9700m, 2000m, 4000m, false, 0m);
            Assert.Equal(11700.00m, after);
            Assert.Equal(12700.00m, ReturnCalculations.EligibleRewardPurchase(after, 1000m, 0m));
        }

        [Fact]
        public void StoredRewardBalance_OldReturnLowersTheNextLevel()
        {
            // ₹9,700 open, ₹8,000 of an earlier item comes back. ₹1,700 is left.
            decimal after = ReturnCalculations.StoredRewardBalance(9700m, 8000m, 0m, false, 0m);
            Assert.Equal(1700.00m, after);

            // A return bigger than the open level stays as a hole. The next
            // ₹7,500 does not open a reward.
            decimal hole = ReturnCalculations.StoredRewardBalance(500m, 8000m, 0m, false, 0m);
            Assert.Equal(-7500.00m, hole);
            Assert.Equal(0.00m, ReturnCalculations.EligibleRewardPurchase(hole, 7500m, 0m));
            Assert.Equal(500.00m, ReturnCalculations.EligibleRewardPurchase(hole, 8000m, 0m));
        }

        [Fact]
        public void StoredRewardBalance_EqualExchangeDoesNotGrowTheLevel()
        {
            Assert.Equal(9700.00m, ReturnCalculations.StoredRewardBalance(9700m, 2000m, 2000m, false, 0m));
        }

        [Fact]
        public void StoredRewardBalance_NewItemIsCountedOnce()
        {
            decimal once = ReturnCalculations.StoredRewardBalance(0m, 0m, 3000m, false, 0m);
            Assert.Equal(3000.00m, once);
            Assert.Equal(3000.00m, ReturnCalculations.StoredRewardBalance(once, 0m, 0m, false, 0m));
        }

        [Fact]
        public void StoredRewardBalance_RedeemSpendsTheSlabAndDropsTheDiscount()
        {
            decimal left = ReturnCalculations.StoredRewardBalance(9700m, 2000m, 4000m, true, 10000m, 200m);
            Assert.Equal(1500.00m, left);
            Assert.True(left < 11700m);
            Assert.Equal(2500.00m, ReturnCalculations.EligibleRewardPurchase(left, 1000m, 0m));
        }

        [Fact]
        public void StoredRewardBalance_RedeemDoesNotForgiveAReturnHole()
        {
            // ₹500 open, ₹8,000 old return, ₹6,000 new. The ₹10,000 slab is not reached.
            // The hole stays. A later ₹9,000 bill still cannot open the reward.
            decimal left = ReturnCalculations.StoredRewardBalance(500m, 8000m, 6000m, true, 10000m, 300m);
            Assert.Equal(-1500.00m, left);
            Assert.Equal(7500.00m, ReturnCalculations.EligibleRewardPurchase(left, 9000m, 0m));
            Assert.Equal(0.00m, ReturnCalculations.EligibleRewardPurchase(left, 1500m, 0m));
        }

        [Fact]
        public void EligibleRewardPurchase_IgnoresNegativeBillAndReturn()
        {
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(0m, -100m, -50m);
            Assert.Equal(0.00m, eligible);
        }

        [Fact]
        public void RewardExchangeLedger_MatchesReceiptLineMath()
        {
            // Normal item: auto 10% + reward 5% = 15%. Price is GST-inclusive.
            ReturnCalculations.CalculateLineAmounts(1000m, 5m, 15m, 2,
                out decimal rewardedTaxable, out decimal rewardedGst, out decimal rewardedGross, out decimal rewardedNet);
            Assert.Equal(2000.00m, rewardedGross);
            Assert.Equal(1700.00m, rewardedNet);
            Assert.Equal(1619.05m, rewardedTaxable);
            Assert.Equal(80.95m, rewardedGst);
            Assert.Equal(rewardedNet, rewardedTaxable + rewardedGst);

            // Same item before reward is accepted. This is the receipt "current bill" figure.
            ReturnCalculations.CalculateLineAmounts(1000m, 5m, 10m, 2,
                out _, out _, out _, out decimal beforeRewardNet);
            Assert.Equal(1800.00m, beforeRewardNet);
            Assert.Equal(100.00m, beforeRewardNet - rewardedNet);

            // Sale discount stays put. Reward is not added on top.
            ReturnCalculations.CalculateLineAmounts(500m, 12m, 20m, 1,
                out decimal saleTaxable, out decimal saleGst, out _, out decimal saleNet);
            Assert.Equal(400.00m, saleNet);
            Assert.Equal(357.14m, saleTaxable);
            Assert.Equal(42.86m, saleGst);
            Assert.Equal(saleNet, saleTaxable + saleGst);

            decimal currentBillBeforeReward = beforeRewardNet + saleNet;
            Assert.Equal(2200.00m, currentBillBeforeReward);
            // Coupon rupees are not added into the reward total.
            decimal eligible = ReturnCalculations.EligibleRewardPurchase(8000m, currentBillBeforeReward);
            Assert.Equal(10200.00m, eligible);

            decimal payableNewItems = rewardedNet + saleNet;
            Assert.Equal(2100.00m, payableNewItems);
            ExchangeSummary collect = ReturnCalculations.CalculateExchange(1500m, payableNewItems);
            Assert.Equal(600.00m, collect.BalanceDue);
            Assert.Equal(0.00m, collect.Shortfall);
            ExchangeSummary refund = ReturnCalculations.CalculateExchange(2500m, payableNewItems);
            Assert.Equal(0.00m, refund.BalanceDue);
            Assert.Equal(400.00m, refund.Shortfall);

            // 70 + 40 cannot become 110. The line percent stops at 100.
            decimal clamped = AutoDiscountHelper.ClampDiscount(70m + 40m);
            Assert.Equal(100m, clamped);
            ReturnCalculations.CalculateLineAmounts(200m, 18m, clamped, 1,
                out decimal freeTaxable, out decimal freeGst, out decimal freeGross, out decimal freeNet);
            Assert.Equal(200.00m, freeGross);
            Assert.Equal(0.00m, freeNet);
            Assert.Equal(0.00m, freeTaxable);
            Assert.Equal(0.00m, freeGst);
        }
    }
}
