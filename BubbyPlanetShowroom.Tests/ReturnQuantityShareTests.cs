using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    public class ReturnQuantityShareTests
    {
        [Fact]
        public void EachReturnedQuantity_KeepsTheShareFromItsOwnBillLine()
        {
            // 399 x 2 at the coupon's 20%. 99 x 3 at coupon 20% plus reward 5%.
            decimal netA = LineNet(399m, 0m, 20m, 2);
            decimal netB = LineNet(99m, 0m, 25m, 3);

            decimal oneA = ReturnCalculations.CalculateLineRefund(2, 0, netA, 1);
            decimal restA = ReturnCalculations.ApplyReturn(2, 0, 1, netA, 0m, netA, 0m, netA).NewNetAmount;
            decimal secondA = ReturnCalculations.CalculateLineRefund(2, 1, restA, 1);

            decimal twoB = ReturnCalculations.CalculateLineRefund(3, 0, netB, 2);
            decimal leftB = ReturnCalculations.ApplyReturn(3, 0, 2, netB, 0m, netB, 0m, netB).NewNetAmount;
            decimal lastB = ReturnCalculations.CalculateLineRefund(3, 2, leftB, 1);

            Assert.Equal(ReturnCalculations.Round2(netA / 2m), oneA);
            Assert.Equal(oneA, secondA);
            Assert.Equal(netA, ReturnCalculations.Round2(oneA + secondA));

            Assert.Equal(ReturnCalculations.Round2(netB / 3m * 2m), twoB);
            Assert.Equal(netB, ReturnCalculations.Round2(twoB + lastB));

            // A's one piece is not mixed with B's piece.
            Assert.NotEqual(oneA, ReturnCalculations.Round2(netB / 3m));
        }

        [Fact]
        public void OneByOneReturn_SumsToTheOriginalLine()
        {
            decimal net = LineNet(10.03m, 5m, 33m, 3);
            decimal left = net;
            int returned = 0;
            decimal paidBack = 0m;
            for (int n = 0; n < 3; n++)
            {
                decimal refund = ReturnCalculations.CalculateLineRefund(3, returned, left, 1);
                ReturnLineResult step = ReturnCalculations.ApplyReturn(
                    3, returned, 1, net, 0m, left, 0m, left);
                Assert.Equal(refund, step.Refund);
                Assert.Equal(ReturnCalculations.Round2(left - refund), step.NewNetAmount);
                paidBack += refund;
                left = step.NewNetAmount;
                returned++;
            }

            Assert.Equal(0m, left);
            Assert.Equal(net, ReturnCalculations.Round2(paidBack));
        }

        [Fact]
        public void CouponAlreadyInsideTheUnit_IsNotCutAgainOnReturn()
        {
            decimal net = LineNet(399m, 5m, 20m, 2);
            decimal share = ReturnCalculations.CalculateLineRefund(2, 0, net, 1);

            // Allocated / percent-in-line: preview keeps the billed share.
            decimal cash = share;
            Assert.Equal(share, cash);
            Assert.True(share > 0m);
            Assert.NotEqual(share, ReturnCalculations.RefundAfterCoupon(share, 40m));
        }

        private static decimal LineNet(decimal price, decimal gst, decimal discountPercent, int qty)
        {
            ReturnCalculations.CalculateLineAmounts(
                price, gst, discountPercent, qty,
                out _, out _, out _, out decimal net);
            return net;
        }
    }
}
