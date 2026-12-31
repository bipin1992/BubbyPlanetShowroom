using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    public class SpecialCustomerRulesTests
    {
        static readonly DateTime BillDate = new DateTime(2026, 11, 1);

        [Theory]
        [InlineData(0, true)]
        [InlineData(7, true)]
        [InlineData(8, false)]
        [InlineData(30, false)]
        public void ReturnWindow_MatchesExistingSevenDayRule(int elapsedDays, bool allowed)
        {
            bool within = SpecialCustomerRules.IsWithinReturnWindow(BillDate, BillDate.AddDays(elapsedDays));
            Assert.Equal(allowed, within);
            Assert.Equal(allowed, SpecialCustomerRules.CanProcessReturn(BillDate, BillDate.AddDays(elapsedDays), false));
        }

        [Fact]
        public void SpecialWindow_AllowsReturnAfterDayEight()
        {
            DateTime closed = BillDate.AddDays(8);
            Assert.False(SpecialCustomerRules.IsWithinReturnWindow(BillDate, closed));
            Assert.True(SpecialCustomerRules.CanProcessReturn(BillDate, closed, true));
        }

        [Fact]
        public void ReturnWindowLabel_ShowsSpecialOnlyWhenNormalWindowIsClosed()
        {
            Assert.Equal("Open", SpecialCustomerRules.ReturnWindowLabel(BillDate, BillDate.AddDays(2), false));
            Assert.Equal("Open + special", SpecialCustomerRules.ReturnWindowLabel(BillDate, BillDate.AddDays(2), true));
            Assert.Equal("Closed", SpecialCustomerRules.ReturnWindowLabel(BillDate, BillDate.AddDays(8), false));
            Assert.Equal("Special open", SpecialCustomerRules.ReturnWindowLabel(BillDate, BillDate.AddDays(8), true));
        }

        [Fact]
        public void DaysSinceBill_NeverGoesNegative()
        {
            Assert.Equal(0, SpecialCustomerRules.DaysSinceBill(BillDate, BillDate));
            Assert.Equal(8, SpecialCustomerRules.DaysSinceBill(BillDate, BillDate.AddDays(8)));
            Assert.Equal(0, SpecialCustomerRules.DaysSinceBill(BillDate, BillDate.AddDays(-1)));
        }

        [Theory]
        [InlineData("9876543210", true)]
        [InlineData("987654321", false)]
        [InlineData("98765432101", false)]
        [InlineData("98765abc10", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsRewardMobile_RequiresTenDigits(string? phone, bool expected)
        {
            Assert.Equal(expected, SpecialCustomerRules.IsRewardMobile(phone));
        }

        [Fact]
        public void MasterPage_BuildsRewardAndReturnActions()
        {
            RunOnSta(() =>
            {
                using var page = new SpecialCustomersPage("Master Admin");
                var buttons = new List<string>();
                CollectText(page, buttons);
                Assert.Contains(buttons, text => text == "Reset reward");
                Assert.Contains(buttons, text => text == "Allow special return");
                Assert.Contains(buttons, text => text == "Close special return");
                var tabNames = new List<string>();
                CollectTabs(page, tabNames);
                Assert.Contains("Reward Reset", tabNames);
                Assert.Contains("Return", tabNames);
            });
        }

        [Fact]
        public void NonMaster_SpecialActionsStayDisabled()
        {
            RunOnSta(() =>
            {
                using var page = new SpecialCustomersPage("Cashier");
                var buttons = new List<Button>();
                CollectButtons(page, buttons);
                Button reset = Assert.Single(buttons, button => button.Text == "Reset reward");
                Button allow = Assert.Single(buttons, button => button.Text == "Allow special return");
                Assert.False(reset.Enabled);
                Assert.False(allow.Enabled);
            });
        }

        static void RunOnSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "UI thread timed out");
            if (error != null)
                throw new Xunit.Sdk.XunitException(error.ToString());
        }

        static void CollectTabs(Control parent, List<string> names)
        {
            if (parent is TabPage page)
                names.Add(page.Text);
            foreach (Control child in parent.Controls)
                CollectTabs(child, names);
        }

        static void CollectText(Control parent, List<string> texts)
        {
            if (parent is Button button)
                texts.Add(button.Text);
            foreach (Control child in parent.Controls)
                CollectText(child, texts);
        }

        static void CollectButtons(Control parent, List<Button> buttons)
        {
            if (parent is Button button)
                buttons.Add(button);
            foreach (Control child in parent.Controls)
                CollectButtons(child, buttons);
        }

        [Theory]
        [InlineData(0, 0, false)]
        [InlineData(10, 10, false)]
        [InlineData(10, 4, false)]
        [InlineData(0, 4, true)]
        [InlineData(10, 11, true)]
        public void CanResetReward_OnlyWhenALaterBillExists(int lastRewardOrderId, int latestOrderId, bool expected)
        {
            Assert.Equal(expected, SpecialCustomerRules.CanResetReward(lastRewardOrderId, latestOrderId));
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(2.5, true)]
        [InlineData(100, true)]
        [InlineData(0, false)]
        [InlineData(-1, false)]
        [InlineData(101, false)]
        public void IsManualRewardPercent_AcceptsAGivenReward(decimal percent, bool expected)
        {
            Assert.Equal(expected, SpecialCustomerRules.IsManualRewardPercent(percent));
        }
    }
}
