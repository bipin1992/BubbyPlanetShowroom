using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    /// <summary>
    /// Fifty bills. Each has its own item count and quantities.
    /// Mobile on or off, reward yes or no, coupon on or off, quantity edits,
    /// then a return. Revenue and closing cash use what is still paid.
    /// Saying no to reward does not block the next bill from asking again.
    /// </summary>
    public class FiftyReceiptWalkTests
    {
        private static readonly DateTime Today = new DateTime(2026, 10, 21);
        private const decimal Opening = 1000m;

        public static IEnumerable<object[]> BillNumbers()
        {
            for (int n = 1; n <= 50; n++)
                yield return new object[] { n };
        }

        [Fact]
        public void FiftyBills_EachHasItsOwnItemsAndQuantities()
        {
            var seen = new HashSet<string>();
            foreach (object[] row in BillNumbers())
            {
                int n = (int)row[0];
                Plan plan = Plan.For(n);
                string key = plan.ItemCount + ":" + string.Join(",", plan.Quantities);
                Assert.True(seen.Add(key), "Bill " + n + " repeats " + key);
                Assert.True(plan.ItemCount >= 1);
                Assert.Contains(plan.Quantities, qty => qty >= 1);
            }

            Assert.Equal(50, seen.Count);
        }

        [Theory]
        [MemberData(nameof(BillNumbers))]
        public void Bill_MobileRewardCouponQtyReturnRevenueAndClosing(int n)
        {
            Plan plan = Plan.For(n);
            var till = new Till(plan.Cash);
            till.AddPlanItems(plan);

            Assert.Equal(plan.ItemCount, till.Items.Count);
            Assert.Equal(plan.Quantities, till.Items.Select(item => item.Qty).ToArray());
            Assert.True(till.Payable() > 0m);
            Assert.False(till.ShouldAskReward());

            till.SetMobile(plan.Mobile);
            Assert.True(till.ShouldAskReward());
            till.AnswerReward(plan.RewardYes, plan.RewardPercent);

            if (!plan.RewardYes)
            {
                Assert.False(till.RewardOn);
                Assert.False(till.ShouldAskReward());
                AssertShown(till, coupon: false, reward: false);
            }
            else
            {
                Assert.True(till.RewardOn);
                Assert.False(till.ShouldAskReward());
                AssertShown(till, coupon: false, reward: true);
            }

                bool couponApplied = till.TryApplyCoupon(plan);
            if (couponApplied)
            {
                AssertShown(till, coupon: true, reward: plan.RewardYes);
                till.RemoveCoupon();
                Assert.False(till.CouponOn);
                AssertShown(till, coupon: false, reward: plan.RewardYes);
                Assert.True(till.TryApplyCoupon(plan));
            }
            else
            {
                Assert.False(till.CouponOn);
                Assert.True(till.MallRewardNet() < plan.MinPurchase);
            }

            int qtyBefore = till.Items[0].Qty;
            till.SetQuantity(0, qtyBefore + 1);
            Assert.Equal(qtyBefore + 1, till.Items[0].Qty);
            Assert.False(till.RewardOn && till.ShouldAskReward());
            if (till.CouponOn)
                AssertShown(till, coupon: true, reward: plan.RewardYes);

            int beforeAdd = till.Items.Count;
            decimal beforeAddPay = till.Payable();
            till.AddItem(plan.ExtraPrice, 1, plan.MallPercent, plan.ExtraGst, plan.ExtraPrice * 0.4m);
            till.RecheckCoupon();
            Assert.Equal(beforeAdd + 1, till.Items.Count);
            Assert.NotEqual(beforeAddPay, till.Payable());

            till.RemoveLastItem();
            till.RecheckCoupon();
            Assert.Equal(beforeAdd, till.Items.Count);

            if (plan.RewardYes)
            {
                till.SetMobile("");
                Assert.False(till.RewardOn);
                Assert.False(till.ShouldAskReward());
                if (till.CouponOn)
                    AssertShown(till, coupon: true, reward: false);
                till.SetMobile(plan.Mobile);
                Assert.True(till.ShouldAskReward());
                till.AnswerReward(true, plan.RewardPercent);
                Assert.True(till.RewardOn);
                Assert.False(till.ShouldAskReward());
            }

            decimal paid = till.Payable();
            Assert.Equal(paid, till.Taxable() + till.GstAmount());
            List<SavedLine> saved = till.Snapshot();

            decimal refund = 0m;
            decimal remaining = 0m;
            decimal remainingCost = 0m;
            for (int i = 0; i < saved.Count; i++)
            {
                int giveBack = 0;
                if (i == 0)
                    giveBack = 1;
                else if (i == saved.Count - 1 && saved.Count > 1)
                    giveBack = saved[i].Qty;

                if (giveBack <= 0)
                {
                    remaining += saved[i].Net;
                    remainingCost += Round2(saved[i].CostPerUnit * saved[i].Qty);
                    continue;
                }

                ReturnLineResult back = ReturnCalculations.ApplyReturn(
                    saved[i].Qty, 0, giveBack,
                    saved[i].Gross, saved[i].Discount, saved[i].Taxable, saved[i].Gst, saved[i].Net);
                refund += back.Refund;
                remaining += back.NewNetAmount;
                remainingCost += Round2(saved[i].CostPerUnit * back.NewRemainingQty);
                Assert.Equal(saved[i].Net, Round2(back.Refund + back.NewNetAmount));
                Assert.Equal(back.NewNetAmount, back.NewTaxableAmount + back.NewGstAmount);
            }

            refund = Round2(refund);
            remaining = Round2(remaining);
            remainingCost = Round2(remainingCost);
            Assert.Equal(paid, Round2(refund + remaining));

            decimal revenue = CouponCalculations.ReportedBilledSale(remaining, 0m, couponInsideLineNets: true);
            Assert.Equal(remaining, revenue);
            Assert.Equal(revenue, SellingCalculations.BilledSaleTotal(revenue));
            Assert.Equal(revenue, SellingCalculations.CombineTotalSale(revenue, refund));
            Assert.Equal(Round2(revenue - remainingCost), CouponCalculations.Profit(revenue, remainingCost));

            string pay = plan.Cash ? "Cash" : "Online";
            decimal closingSale = plan.Cash ? ClosingCashCalculations.CashBillContribution(revenue) : 0m;
            decimal sameDayRefund = ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Cash", refund, Today, Today, pay);
            decimal nextDayRefund = ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Cash", refund, Today, Today.AddDays(-1), pay);

            if (plan.Cash)
            {
                Assert.Equal(revenue, closingSale);
                Assert.Equal(0m, sameDayRefund);
                Assert.Equal(-refund, nextDayRefund);
                Assert.Equal(Opening + revenue, ClosingCashCalculations.CounterTotal(Opening, closingSale));
            }
            else
            {
                Assert.Equal(0m, closingSale);
                Assert.Equal(-refund, sameDayRefund);
                Assert.Equal(-refund, nextDayRefund);
                Assert.Equal(Opening, ClosingCashCalculations.CounterTotal(Opening, closingSale));
                Assert.Equal(Opening - refund, ClosingCashCalculations.CounterTotal(Opening, 0m, 0m, refund));
            }

            if (!plan.RewardYes)
            {
                till.ResetBill();
                Assert.False(till.ShouldAskReward());
                till.AddItem(500m, 1, plan.MallPercent, 0m, 200m);
                till.SetMobile(plan.Mobile);
                Assert.True(till.ShouldAskReward());
            }
        }

        private static void AssertShown(Till till, bool coupon, bool reward)
        {
            foreach (Till.Item item in till.Items)
            {
                decimal expected = coupon
                    ? CouponSaleMath.CouponLinePercent(till.CouponPercent, reward ? till.RewardPercent : 0m)
                    : CouponSaleMath.LinePercent(item.Mall, 0m, reward ? till.RewardPercent : 0m, false);
                Assert.Equal(expected, till.Shown(item));
            }
        }

        private static decimal Round2(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        private sealed class Plan
        {
            public int ItemCount;
            public int[] Quantities = Array.Empty<int>();
            public decimal[] Prices = Array.Empty<decimal>();
            public decimal[] Gst = Array.Empty<decimal>();
            public decimal MallPercent;
            public decimal RewardPercent;
            public bool RewardYes;
            public bool Cash;
            public string Mobile = "";
            public string CouponKind = "percent";
            public decimal CouponPercent;
            public decimal FixedAmount;
            public decimal MinPurchase;
            public decimal ExtraPrice;
            public decimal ExtraGst;

            public static Plan For(int n)
            {
                int count = 1 + (n % 5);
                var qty = new int[count];
                var prices = new decimal[count];
                var gst = new decimal[count];
                decimal[] gstChoices = { 0m, 5m, 12m, 18m };
                for (int i = 0; i < count; i++)
                {
                    qty[i] = i == 0 ? n : 1 + ((n + i) % 4);
                    prices[i] = 250m + (n * 30m) + (i * 120m);
                    gst[i] = gstChoices[(n + i) % gstChoices.Length];
                }

                string kind = n % 3 == 0 ? "fixed" : "percent";
                return new Plan
                {
                    ItemCount = count,
                    Quantities = qty,
                    Prices = prices,
                    Gst = gst,
                    MallPercent = n % 4 == 0 ? 0m : 10m,
                    RewardPercent = 5m + (n % 3) * 5m,
                    RewardYes = n % 2 == 1,
                    Cash = n % 3 != 0,
                    Mobile = (9000000000L + n).ToString(),
                    CouponKind = kind,
                    CouponPercent = kind == "percent" ? 10m + (n % 4) * 5m : 0m,
                    FixedAmount = 100m,
                    MinPurchase = 1000m,
                    ExtraPrice = 180m + n,
                    ExtraGst = gstChoices[n % gstChoices.Length]
                };
            }
        }

        private sealed class SavedLine
        {
            public int Qty;
            public decimal Gross;
            public decimal Discount;
            public decimal Taxable;
            public decimal Gst;
            public decimal Net;
            public decimal CostPerUnit;
        }

        private sealed class Till
        {
            public sealed class Item
            {
                public decimal Price;
                public int Qty;
                public decimal Mall;
                public decimal Gst;
                public decimal CostPerUnit;
            }

            private string mobile = "";
            private string lastRewardMobile = "";
            private string lastAskMobile = "";
            private decimal lastAskTotal = -1m;
            private bool fixedCoupon;
            private decimal fixedAmount;
            private decimal minPurchase;

            public Till(bool cashBill)
            {
                _ = cashBill;
            }

            public List<Item> Items { get; } = new List<Item>();
            public bool RewardOn { get; private set; }
            public decimal RewardPercent { get; private set; }
            public bool CouponOn { get; private set; }
            public decimal CouponPercent { get; private set; }

            public void AddPlanItems(Plan plan)
            {
                for (int i = 0; i < plan.ItemCount; i++)
                    AddItem(plan.Prices[i], plan.Quantities[i], plan.MallPercent, plan.Gst[i], Round2(plan.Prices[i] * 0.4m));
            }

            public void AddItem(decimal price, int qty, decimal mall, decimal gst, decimal costPerUnit)
            {
                Items.Add(new Item
                {
                    Price = price,
                    Qty = qty,
                    Mall = mall,
                    Gst = gst,
                    CostPerUnit = costPerUnit
                });
                RecheckCoupon();
            }

            public void RemoveLastItem()
            {
                if (Items.Count > 0)
                    Items.RemoveAt(Items.Count - 1);
                RecheckCoupon();
            }

            public void SetQuantity(int index, int qty)
            {
                Items[index].Qty = qty;
                RecheckCoupon();
            }

            public void SetMobile(string next)
            {
                if (RewardOn && lastRewardMobile.Length > 0 && next != lastRewardMobile)
                    DropReward();

                mobile = next ?? "";
                if (mobile.Length != 10)
                {
                    if (RewardOn)
                        DropReward();
                    lastRewardMobile = "";
                    lastAskMobile = "";
                    lastAskTotal = -1m;
                }
            }

            public bool ShouldAskReward()
            {
                if (RewardOn)
                    return false;
                if (mobile.Length != 10 || Payable() <= 0m)
                    return false;
                if (lastAskMobile == mobile && lastAskTotal == Payable())
                    return false;
                return true;
            }

            public void AnswerReward(bool yes, decimal offeredPercent)
            {
                Assert.True(ShouldAskReward());
                if (!yes || Items.Count == 0)
                {
                    RewardOn = false;
                    RewardPercent = 0m;
                    lastAskMobile = mobile;
                    lastAskTotal = Payable();
                    return;
                }

                RewardOn = true;
                RewardPercent = offeredPercent;
                lastRewardMobile = mobile;
                lastAskMobile = mobile;
                lastAskTotal = Payable();
            }

            public bool TryApplyCoupon(Plan plan)
            {
                decimal percentArg = plan.CouponKind == "percent" ? plan.CouponPercent : 0m;
                decimal amount = plan.CouponKind == "fixed" ? plan.FixedAmount : 0m;
                decimal offer = CouponSaleMath.CouponOfferPercent(plan.CouponKind, percentArg, amount, plan.MinPurchase);
                CouponCheckResult check = CouponCalculations.Evaluate(
                    "BILL" + plan.Mobile,
                    true,
                    Today,
                    new DateTime(2026, 10, 1),
                    new DateTime(2026, 10, 31),
                    true,
                    plan.MinPurchase,
                    amount,
                    MallRewardNet(),
                    percentArg);
                if (!check.Applied || offer <= 0m)
                {
                    CouponOn = false;
                    CouponPercent = 0m;
                    fixedCoupon = false;
                    return false;
                }

                CouponOn = true;
                CouponPercent = offer;
                fixedCoupon = plan.CouponKind == "fixed";
                fixedAmount = amount;
                minPurchase = plan.MinPurchase;
                return true;
            }

            public void RemoveCoupon()
            {
                CouponOn = false;
                CouponPercent = 0m;
                fixedCoupon = false;
            }

            public void RecheckCoupon()
            {
                if (!CouponOn || !fixedCoupon)
                    return;

                CouponCheckResult check = CouponCalculations.Evaluate(
                    "SAVE",
                    true,
                    Today,
                    new DateTime(2026, 10, 1),
                    new DateTime(2026, 10, 31),
                    true,
                    minPurchase,
                    fixedAmount,
                    MallRewardNet(),
                    0m);
                if (!check.Applied)
                    RemoveCoupon();
            }

            public void ResetBill()
            {
                Items.Clear();
                mobile = "";
                CouponOn = false;
                CouponPercent = 0m;
                fixedCoupon = false;
                DropReward();
            }

            public decimal Shown(Item item)
            {
                decimal reward = RewardOn ? RewardPercent : 0m;
                if (CouponOn && CouponPercent > 0m)
                    return CouponSaleMath.CouponLinePercent(CouponPercent, reward);
                return CouponSaleMath.LinePercent(item.Mall, 0m, reward, false);
            }

            public decimal Payable()
            {
                decimal total = 0m;
                foreach (Item item in Items)
                    total += Net(item);
                return Round2(total);
            }

            public decimal Taxable()
            {
                decimal total = 0m;
                foreach (Item item in Items)
                {
                    Split(item, out decimal taxable, out _, out _, out _);
                    total += taxable;
                }
                return Round2(total);
            }

            public decimal GstAmount()
            {
                decimal total = 0m;
                foreach (Item item in Items)
                {
                    Split(item, out _, out decimal gst, out _, out _);
                    total += gst;
                }
                return Round2(total);
            }

            public decimal MallRewardNet()
            {
                decimal total = 0m;
                decimal reward = RewardOn ? RewardPercent : 0m;
                foreach (Item item in Items)
                {
                    decimal percent = CouponSaleMath.LinePercent(item.Mall, 0m, reward, false);
                    ReturnCalculations.CalculateLineAmounts(
                        item.Price, item.Gst, percent, item.Qty,
                        out _, out _, out _, out decimal net);
                    total += net;
                }
                return Round2(total);
            }

            public List<SavedLine> Snapshot()
            {
                var saved = new List<SavedLine>();
                foreach (Item item in Items)
                {
                    Split(item, out decimal taxable, out decimal gst, out decimal gross, out decimal net);
                    saved.Add(new SavedLine
                    {
                        Qty = item.Qty,
                        Gross = gross,
                        Discount = Round2(gross - net),
                        Taxable = taxable,
                        Gst = gst,
                        Net = net,
                        CostPerUnit = item.CostPerUnit
                    });
                }
                return saved;
            }

            private decimal Net(Item item)
            {
                Split(item, out _, out _, out _, out decimal net);
                return net;
            }

            private void Split(Item item, out decimal taxable, out decimal gst, out decimal gross, out decimal net)
            {
                ReturnCalculations.CalculateLineAmounts(
                    item.Price, item.Gst, Shown(item), item.Qty,
                    out taxable, out gst, out gross, out net);
            }

            private void DropReward()
            {
                RewardOn = false;
                RewardPercent = 0m;
                lastRewardMobile = "";
                lastAskMobile = "";
                lastAskTotal = -1m;
            }
        }
    }
}
