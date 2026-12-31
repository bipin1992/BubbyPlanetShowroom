using System;
using System.Collections.Generic;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    public class CouponCustomerAccessTests
    {
        [Theory]
        [InlineData("9876543210", "9876543210")]
        [InlineData(" 98765 43210 ", "9876543210")]
        [InlineData("+919876543210", "9876543210")]
        [InlineData("98765", "98765")]
        [InlineData("", "")]
        public void NormalizePhone_KeepsLastTenDigits(string raw, string expected)
        {
            Assert.Equal(expected, CouponCustomerAccess.NormalizePhone(raw));
        }

        [Fact]
        public void CommonCoupon_NeedsMobileAndCountsUses()
        {
            CouponPhoneGateResult nobodyTyped = CouponCustomerAccess.CheckAssignedUse(
                "BUBBY10",
                "",
                hasAssignments: false,
                phoneIsAssigned: false,
                usesPerPhone: 1,
                redeemedCount: 0);
            Assert.False(nobodyTyped.Allowed);
            Assert.Equal("Enter mobile", nobodyTyped.Status);

            CouponPhoneGateResult firstUse = CouponCustomerAccess.CheckAssignedUse(
                "BUBBY10",
                "9000000001",
                hasAssignments: false,
                phoneIsAssigned: false,
                usesPerPhone: 1,
                redeemedCount: 0);
            Assert.True(firstUse.Allowed);

            CouponPhoneGateResult usedUp = CouponCustomerAccess.CheckAssignedUse(
                "BUBBY10",
                "9876543210",
                hasAssignments: false,
                phoneIsAssigned: false,
                usesPerPhone: 1,
                redeemedCount: 1);
            Assert.False(usedUp.Allowed);
            Assert.Equal("Already used", usedUp.Status);
        }

        [Fact]
        public void SpecialCoupon_WithoutMobiles_IsNotOpenToEveryone()
        {
            CouponPhoneGateResult waiting = CouponCustomerAccess.CheckAssignedUse(
                "VIP50",
                "9876543210",
                hasAssignments: false,
                phoneIsAssigned: false,
                usesPerPhone: 1,
                redeemedCount: 0,
                specialOnly: true);

            Assert.False(waiting.Allowed);
            Assert.Equal("Assign mobiles", waiting.Status);
        }

        [Fact]
        public void AssignedCoupon_RequiresTheMobile()
        {
            CouponPhoneGateResult missing = CouponCustomerAccess.CheckAssignedUse(
                "VIP50",
                "",
                hasAssignments: true,
                phoneIsAssigned: false,
                usesPerPhone: 1,
                redeemedCount: 0);
            Assert.False(missing.Allowed);
            Assert.Equal("Enter mobile", missing.Status);

            CouponPhoneGateResult other = CouponCustomerAccess.CheckAssignedUse(
                "VIP50",
                "9999999999",
                hasAssignments: true,
                phoneIsAssigned: false,
                usesPerPhone: 1,
                redeemedCount: 0);
            Assert.False(other.Allowed);
            Assert.Equal("Not for this number", other.Status);
        }

        [Fact]
        public void AssignedCoupon_BlocksWhenUsesAreFinished()
        {
            CouponPhoneGateResult once = CouponCustomerAccess.CheckAssignedUse(
                "VIP50",
                "9876543210",
                hasAssignments: true,
                phoneIsAssigned: true,
                usesPerPhone: 1,
                redeemedCount: 1);
            Assert.False(once.Allowed);
            Assert.Equal("Already used", once.Status);

            CouponPhoneGateResult third = CouponCustomerAccess.CheckAssignedUse(
                "VIP50",
                "9876543210",
                hasAssignments: true,
                phoneIsAssigned: true,
                usesPerPhone: 3,
                redeemedCount: 2);
            Assert.True(third.Allowed);

            CouponPhoneGateResult done = CouponCustomerAccess.CheckAssignedUse(
                "VIP50",
                "9876543210",
                hasAssignments: true,
                phoneIsAssigned: true,
                usesPerPhone: 3,
                redeemedCount: 3);
            Assert.False(done.Allowed);
        }

        [Fact]
        public void CheckDateAndUses_BlocksAfterTheSavedLimitAndOutsideTheDates()
        {
            DateTime today = new DateTime(2026, 10, 18);
            DateTime from = new DateTime(2026, 10, 1);
            DateTime until = new DateTime(2026, 10, 31);

            CouponPhoneGateResult second = CouponCustomerAccess.CheckDateAndUses(
                "C50", today, from, until, true, 2, 1);
            Assert.True(second.Allowed);

            CouponPhoneGateResult third = CouponCustomerAccess.CheckDateAndUses(
                "C50", today, from, until, true, 2, 2);
            Assert.False(third.Allowed);
            Assert.Equal("Already used", third.Status);
            Assert.Contains("2 mein se 2", third.Message);
            Assert.Contains("31-Oct-2026", third.Message);

            CouponPhoneGateResult expired = CouponCustomerAccess.CheckDateAndUses(
                "C50", new DateTime(2026, 11, 1), from, until, true, 2, 0);
            Assert.False(expired.Allowed);
            Assert.Equal("Expired", expired.Status);
            Assert.Contains("tak valid", expired.Message);
        }

        [Fact]
        public void UsesLeft_TreatsZeroLimitAsOne()
        {
            Assert.Equal(1, CouponCustomerAccess.AllowedUses(0));
            Assert.Equal(0, CouponCustomerAccess.UsesLeft(1, 1));
            Assert.Equal(2, CouponCustomerAccess.UsesLeft(3, 1));
        }

        [Fact]
        public void BandsFor_SplitsTop50IntoGroupsOfTen()
        {
            CouponCustomerAccess.RankBand[] top10 = CouponCustomerAccess.BandsFor(10);
            Assert.Single(top10);
            Assert.Equal(1, top10[0].From);
            Assert.Equal(10, top10[0].To);

            CouponCustomerAccess.RankBand[] top50 = CouponCustomerAccess.BandsFor(50);
            Assert.Equal(5, top50.Length);
            Assert.Equal(1, top50[0].From);
            Assert.Equal(11, top50[1].From);
            Assert.Equal(41, top50[4].From);
            Assert.Equal(50, top50[4].To);
            Assert.True(CouponCustomerAccess.RankInBand(11, 11, 20));
            Assert.False(CouponCustomerAccess.RankInBand(10, 11, 20));

            CouponCustomerAccess.RankBand[] top15 = CouponCustomerAccess.BandsFor(15);
            Assert.Equal(2, top15.Length);
            Assert.Equal(11, top15[1].From);
            Assert.Equal(15, top15[1].To);

            CouponCustomerAccess.RankBand[] top100 = CouponCustomerAccess.BandsFor(100);
            Assert.Equal(10, top100.Length);
            Assert.Equal(91, top100[9].From);
            Assert.Equal(100, top100[9].To);

            CouponCustomerAccess.RankBand[] top1000 = CouponCustomerAccess.BandsFor(1000);
            Assert.Equal(100, top1000.Length);
            Assert.Equal(991, top1000[99].From);
            Assert.Equal(1000, top1000[99].To);
        }

        [Fact]
        public void ClipRankRange_KeepsATypedSliceOfTheList()
        {
            (bool firstFound, int firstFrom, int firstTo) = CouponCustomerAccess.ClipRankRange(1, 51, 1000);
            Assert.True(firstFound);
            Assert.Equal(1, firstFrom);
            Assert.Equal(51, firstTo);

            (bool secondFound, int secondFrom, int secondTo) = CouponCustomerAccess.ClipRankRange(52, 101, 1000);
            Assert.True(secondFound);
            Assert.Equal(52, secondFrom);
            Assert.Equal(101, secondTo);

            (bool pastFound, _, _) = CouponCustomerAccess.ClipRankRange(52, 101, 40);
            Assert.False(pastFound);

            (bool visibleSlice, _, _) = CouponCustomerAccess.ClipRankRange(51, 100, 50);
            Assert.False(visibleSlice);

            (bool fullList, int sliceFrom, int sliceTo) = CouponCustomerAccess.ClipRankRange(51, 100, 1202);
            Assert.True(fullList);
            Assert.Equal(51, sliceFrom);
            Assert.Equal(100, sliceTo);

            (bool wideFound, int wideFrom, int wideTo) = CouponCustomerAccess.ClipRankRange(1, 5000, 100);
            Assert.True(wideFound);
            Assert.Equal(1, wideFrom);
            Assert.Equal(100, wideTo);

            (bool backwardsFound, _, _) = CouponCustomerAccess.ClipRankRange(80, 10, 1000);
            Assert.False(backwardsFound);
        }

        [Fact]
        public void CustomersAlreadyHoldingACoupon_BlocksASecondCoupon()
        {
            var held = new Dictionary<string, string>
            {
                ["1000000034"] = "C50",
                ["1000000041"] = "c50"
            };
            var names = new Dictionary<string, string>
            {
                ["1000000034"] = "Anjali singh"
            };

            List<CouponCustomerAccess.HeldCoupon> clear = CouponCustomerAccess.CustomersAlreadyHoldingACoupon(
                new[] { "1000000907" }, held, names);
            Assert.Empty(clear);

            List<CouponCustomerAccess.HeldCoupon> taken = CouponCustomerAccess.CustomersAlreadyHoldingACoupon(
                new[] { "1000000034", "1000000034", "1000000041", "1000000907" }, held, names);
            Assert.Equal(2, taken.Count);
            Assert.Equal("Anjali singh", taken[0].CustomerName);
            Assert.Equal("C50", taken[0].Code);
            Assert.Equal("C50", taken[1].Code);

            string message = CouponCustomerAccess.BlockedBecauseAlreadyAssigned(taken);
            Assert.Contains("Nothing was assigned", message);
            Assert.Contains("1000000034", message);
            Assert.Contains("C50", message);
        }

        [Fact]
        public void NormalizeTopCount_KeepsTypedSizeInsideTheLimit()
        {
            Assert.Equal(10, CouponCustomerAccess.NormalizeTopCount(0));
            Assert.Equal(10, CouponCustomerAccess.NormalizeTopCount(10));
            Assert.Equal(100, CouponCustomerAccess.NormalizeTopCount(100));
            Assert.Equal(1000, CouponCustomerAccess.NormalizeTopCount(1000));
            Assert.Equal(CouponCustomerAccess.MaxTopList, CouponCustomerAccess.NormalizeTopCount(9000));
        }

        [Fact]
        public void ThisMonth_IsTheCalendarMonth()
        {
            (DateTime from, DateTime toExclusive) = CouponCustomerAccess.ThisMonth(new DateTime(2026, 10, 7));
            Assert.Equal(new DateTime(2026, 10, 1), from);
            Assert.Equal(new DateTime(2026, 11, 1), toExclusive);
        }
    }
}
