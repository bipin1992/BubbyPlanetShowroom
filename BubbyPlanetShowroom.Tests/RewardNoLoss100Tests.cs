using System;
using System.Collections.Generic;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    /// <summary>
    /// One hundred reward visits. A return comes off once, a new item goes on
    /// once, and a redeemed reward does not leave its discount behind.
    /// </summary>
    public class RewardNoLoss100Tests
    {
        public static IEnumerable<object[]> HundredCases()
        {
            int n = 0;

            for (int i = 1; i <= 15; i++)
                yield return Row(++n, "return-only", i * 1000m, i * 100m, 0m, false, 10000m, 0m);

            for (int i = 1; i <= 10; i++)
                yield return Row(++n, "return-bigger-than-level", i * 100m, i * 100m + 2500m, 0m, false, 10000m, 0m);

            for (int i = 1; i <= 10; i++)
                yield return Row(++n, "new-item-only", 0m, 0m, i * 750m, false, 10000m, 0m);

            for (int i = 1; i <= 10; i++)
                yield return Row(++n, "equal-exchange", 20000m, i * 300m, i * 300m, false, 10000m, 0m);

            for (int i = 1; i <= 10; i++)
                yield return Row(++n, "trade-up", 8000m, i * 200m, i * 500m, false, 10000m, 0m);

            for (int i = 1; i <= 10; i++)
                yield return Row(++n, "trade-down", 8000m, i * 500m, i * 200m, false, 10000m, 0m);

            for (int i = 1; i <= 15; i++)
            {
                decimal added = 2000m + (i * 50m);
                yield return Row(++n, "redeem", 12000m, 500m + (i * 100m), added, true, 10000m, Money(added * 0.05m));
            }

            for (int i = 1; i <= 10; i++)
                yield return Row(++n, "slab-not-reached", i * 400m, 3000m, 100m, true, 10000m, 25m);

            yield return Row(++n, "edge-empty", 0m, 0m, 0m, false, 10000m, 0m);
            yield return Row(++n, "edge-return-all", 5000m, 5000m, 0m, false, 10000m, 0m);
            yield return Row(++n, "edge-paisa", 100.10m, 0.05m, 10.55m, false, 10000m, 0m);
            yield return Row(++n, "edge-large", 250000m, 123456.78m, 1000m, false, 10000m, 0m);
            yield return Row(++n, "edge-exact-slab", 10000m, 0m, 0m, true, 10000m, 0m);
            yield return Row(++n, "edge-discount-wipes-rest", 10000m, 0m, 200m, true, 10000m, 200m);
            yield return Row(++n, "edge-deeper-hole", -2000m, 500m, 0m, false, 10000m, 0m);
            yield return Row(++n, "edge-classic-redeem", 9700m, 2000m, 4000m, true, 10000m, 200m);
            yield return Row(++n, "edge-discount-bigger-than-rest", 10100m, 0m, 0m, true, 10000m, 200m);
            yield return Row(++n, "edge-hole-survives-redeem", 500m, 8000m, 6000m, true, 10000m, 300m);
        }

        [Theory]
        [MemberData(nameof(HundredCases))]
        public void Case_DoesNotCreateAShopLoss(
            int number,
            string kind,
            decimal open,
            decimal returned,
            decimal newItems,
            bool redeem,
            decimal slab,
            decimal discount)
        {
            Assert.InRange(number, 1, 100);
            Assert.False(string.IsNullOrWhiteSpace(kind));

            decimal stored = ReturnCalculations.StoredRewardBalance(
                open, returned, newItems, redeem, slab, discount);

            decimal raw = Money(open - returned + newItems);
            decimal expected = !redeem || raw < slab
                ? raw
                : Math.Max(0m, Money(raw - slab - discount));

            Assert.Equal(expected, stored);

            // A return never adds money, and it is not left inside the level.
            Assert.True(stored <= Money(open + Math.Max(0m, newItems)) + 0.001m);
            if (!redeem)
                Assert.Equal(open, Money(stored - newItems + returned));

            // Asking again with the same new items would be a second credit.
            if (newItems > 0)
            {
                decimal creditedAgain = ReturnCalculations.StoredRewardBalance(stored, 0m, newItems, false, 0m, 0m);
                Assert.Equal(Money(stored + newItems), creditedAgain);
                Assert.True(creditedAgain > stored);
            }

            // The next bill starts from the saved level. This return is not cut again.
            decimal next = ReturnCalculations.EligibleRewardPurchase(stored, 1000m, 0m);
            decimal cutAgain = ReturnCalculations.EligibleRewardPurchase(stored, 1000m, returned);
            Assert.Equal(Math.Max(0m, Money(stored + 1000m)), next);
            if (returned > 0 && stored > 0)
                Assert.True(next > cutAgain);

            if (redeem && raw >= slab && discount > 0)
                Assert.True(stored <= Math.Max(0m, Money(raw - slab - discount)));

            if (stored < 0)
            {
                Assert.Equal(0m, ReturnCalculations.EligibleRewardPurchase(stored, -stored, 0m));
                Assert.Equal(0m, ReturnCalculations.EligibleRewardPurchase(stored, Money(-stored - 0.01m), 0m));
            }
        }

        static object[] Row(
            int number,
            string kind,
            decimal open,
            decimal returned,
            decimal newItems,
            bool redeem,
            decimal slab,
            decimal discount)
        {
            return new object[] { number, kind, open, returned, newItems, redeem, slab, discount };
        }

        static decimal Money(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }
    }
}
