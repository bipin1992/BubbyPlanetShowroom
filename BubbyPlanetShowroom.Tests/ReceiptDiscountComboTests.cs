using System.Collections.Generic;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    /// <summary>
    /// Same rules as the receipt screen.
    /// A typed sale percent stays fixed. Reward and a percent coupon
    /// apply only on items that were not typed over. A percent coupon
    /// replaces mall there. A rupee coupon is cut once after that.
    /// The footer parts add back to the gross, and the discount never passes 100%.
    /// </summary>
    public class ReceiptDiscountComboTests
    {
        public static IEnumerable<object[]> Cases()
        {
            decimal[] malls = { 0m, 10m };
            decimal[] manuals = { 0m, 50m };
            bool[] rewards = { false, true };
            decimal[] couponPercents = { 0m, 20m };
            decimal[] couponRupees = { 0m, 40m };
            decimal[] prices = { 399m, 1180m };
            decimal[] gstRates = { 0m, 18m };

            foreach (decimal mall in malls)
            foreach (decimal manual in manuals)
            foreach (bool reward in rewards)
            foreach (decimal couponPercent in couponPercents)
            foreach (decimal rupees in couponRupees)
            foreach (decimal price in prices)
            foreach (decimal gst in gstRates)
            {
                if (couponPercent > 0m && rupees > 0m)
                    continue;
                yield return new object[] { mall, manual, reward, couponPercent, rupees, price, gst };
            }
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void EveryDiscountMix_FooterAddsUp_AndDiscountStaysWithin100(
            decimal mall,
            decimal manual,
            bool rewardOn,
            decimal couponPercent,
            decimal couponRupees,
            decimal price,
            decimal gst)
        {
            const decimal rewardPercent = 10m;
            decimal reward = rewardOn ? rewardPercent : 0m;
            bool manualRow = manual > 0m;
            decimal shown = ShownPercent(mall, manual, reward, couponPercent, manualRow);

            Assert.InRange(shown, 0m, 100m);

            ReturnCalculations.CalculateLineAmounts(
                price, gst, shown, 1,
                out decimal taxable, out decimal gstAmount, out decimal gross, out decimal net);
            Assert.Equal(net, taxable + gstAmount);

            decimal mallPassed = manualRow || couponPercent > 0m ? 0m : mall;
            decimal manualPassed = manualRow ? manual : 0m;
            decimal rewardPassed = manualRow ? 0m : reward;
            decimal couponPassed = manualRow ? 0m : couponPercent;
            ReceiptCalculations.SplitLineCuts(
                price, 1, mallPassed, manualPassed, rewardPassed, couponPassed,
                out decimal splitGross, out decimal splitNet,
                out decimal mallRupees, out decimal manualRupees, out decimal rewardRupees, out decimal couponPercentRupees);

            Assert.Equal(gross, splitGross);
            Assert.Equal(net, splitNet);
            Assert.Equal(gross, mallRupees + manualRupees + rewardRupees + couponPercentRupees + net);

            if (manualRow || couponPercent > 0m)
                Assert.Equal(0m, mallRupees);
            else if (mall > 0m && shown < 100m && price > 0m)
                Assert.True(mallRupees > 0m);

            if (!rewardOn || manualRow)
                Assert.Equal(0m, rewardRupees);
            else if (shown < 100m && price > 0m)
                Assert.True(rewardRupees > 0m);

            if (manualRow)
                Assert.Equal(0m, couponPercentRupees);
            else if (couponPercent > 0m && shown < 100m && price > 0m)
                Assert.True(couponPercentRupees > 0m);

            decimal payable = CouponCalculations.PayableAfterCoupon(net, couponRupees);
            decimal footerCoupon = couponPercent > 0m ? couponPercentRupees : couponRupees;
            Assert.Equal(gross, mallRupees + manualRupees + rewardRupees + footerCoupon + payable);

            var lines = ReceiptCalculations.SaleBillLines(new ReceiptCalculations.SaleCuts
            {
                Gross = gross,
                MallRupees = mallRupees,
                MallPercent = mallPassed,
                ManualRupees = manualRupees,
                ManualPercent = manualPassed,
                RewardPercent = reward,
                RewardRupees = rewardRupees,
                CouponCode = footerCoupon > 0m ? "SAVE" : "",
                CouponPercent = couponPercent,
                CouponRupees = footerCoupon,
                Payable = payable
            });
            Assert.Contains("PAYABLE: " + payable.ToString("0.00"), lines);
            if (manualRupees > 0m)
                Assert.Contains("Manual discount (" + manual.ToString("0.##") + "%): -" + manualRupees.ToString("0.00"), lines);
            if (rewardRupees > 0m)
                Assert.Contains("Reward (10%): -" + rewardRupees.ToString("0.00"), lines);
        }

        [Fact]
        public void TypedManualPlusReward_On399_MatchesFooter()
        {
            decimal shown = ShownPercent(0m, 50m, 10m, 0m, true);
            Assert.Equal(50m, shown);
            ReturnCalculations.CalculateLineAmounts(399m, 0m, shown, 1, out _, out _, out decimal gross, out decimal net);
            ReceiptCalculations.SplitLineCuts(399m, 1, 0m, 50m, 0m, 0m, out _, out _, out _, out decimal manualRupees, out decimal rewardRupees, out _);
            Assert.Equal(399m, gross);
            Assert.Equal(199.50m, net);
            Assert.Equal(199.50m, manualRupees);
            Assert.Equal(0m, rewardRupees);
            Assert.Equal(net, gross - manualRupees);
        }

        [Fact]
        public void TypedZero_ReplacesMall_AndStaysAtRewardPlusCoupon()
        {
            Assert.True(CouponSaleMath.ManualOverwrite(30m, 10m, false, 0m, out decimal manual));
            Assert.Equal(30m, manual);

            Assert.True(CouponSaleMath.ManualOverwrite(0m, 30m, true, 30m, out manual));
            Assert.Equal(0m, manual);
            Assert.Equal(0m, CouponSaleMath.LinePercent(10m, manual, 0m, true));

            Assert.True(CouponSaleMath.ManualOverwrite(0m, 60m, true, 30m, out manual));
            Assert.Equal(0m, manual);
            Assert.Equal(0m, CouponSaleMath.LinePercent(10m, manual, 10m, true));

            Assert.False(CouponSaleMath.ManualOverwrite(40m, 40m, false, 0m, out manual));
            Assert.Equal(30m, CouponSaleMath.CouponLinePercent(20m, 10m));

            Assert.True(CouponSaleMath.ManualOverwrite(60m, 60m, true, 30m, out manual));
            Assert.Equal(30m, manual);

            ReceiptCalculations.SplitLineCuts(
                399m, 1, 0m, 0m, 10m, 20m,
                out decimal gross, out decimal net,
                out decimal mallRupees, out decimal manualRupees, out decimal rewardRupees, out decimal couponRupees);
            Assert.Equal(0m, mallRupees);
            Assert.Equal(0m, manualRupees);
            Assert.True(rewardRupees > 0m && couponRupees > 0m);
            Assert.Equal(gross, mallRupees + manualRupees + rewardRupees + couponRupees + net);
        }

        [Fact]
        public void SavedManual30_RewardAndCouponAddAndComeOffAroundIt()
        {
            const decimal savedManual = 30m;
            Assert.Equal(30m, CouponSaleMath.LinePercent(10m, savedManual, 10m, true));
            Assert.Equal(30m, CouponSaleMath.LinePercent(10m, savedManual, 0m, true));
            Assert.Equal(savedManual, CouponSaleMath.ClampPercent(savedManual));
        }

        private static decimal ShownPercent(
            decimal mall,
            decimal manual,
            decimal reward,
            decimal couponPercent,
            bool manualRow)
        {
            if (manualRow)
                return CouponSaleMath.ClampPercent(manual);
            if (couponPercent > 0m)
                return CouponSaleMath.ClampPercent(couponPercent + reward);
            return CouponSaleMath.LinePercent(mall, 0m, reward, false);
        }
    }
}
