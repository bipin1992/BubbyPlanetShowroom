using System;
using Xunit;

namespace BubbyPlanetShowroom.Tests
{
    /// <summary>
    /// Hand-checked bills. Receipt payable, return refund, revenue and closing
    /// cash must be the same rupee the customer actually paid.
    /// </summary>
    public class CouponMoneyCrossCheckTests
    {
        private static readonly DateTime Today = new DateTime(2026, 10, 20);

        private sealed class Row
        {
            public decimal Price;
            public int Qty;
            public decimal Gst;
            public decimal Auto;
            public decimal Manual;
            public decimal Reward;
            public bool ManualRow;
            public decimal Cost;
        }

        private sealed class Saved
        {
            public decimal ItemsBeforeCoupon;
            public decimal Payable;
            public decimal Coupon;
            public decimal Taxable;
            public decimal Gst;
            public decimal Cost;
            public decimal[] Nets = Array.Empty<decimal>();
            public decimal[] Shares = Array.Empty<decimal>();
            public decimal[] Taxables = Array.Empty<decimal>();
            public decimal[] Gsts = Array.Empty<decimal>();
            public decimal[] Discounts = Array.Empty<decimal>();
        }

        private static Saved Save(Row[] rows, string code, decimal couponRupees, decimal couponPercent = 0m, decimal minPurchase = 0m)
        {
            int n = rows.Length;
            var nets = new decimal[n];
            var taxables = new decimal[n];
            var gsts = new decimal[n];
            var discounts = new decimal[n];
            decimal items = 0m;
            decimal cost = 0m;

            for (int i = 0; i < n; i++)
            {
                decimal percent = CouponSaleMath.LinePercent(rows[i].Auto, rows[i].Manual, rows[i].Reward, rows[i].ManualRow);
                ReturnCalculations.CalculateLineAmounts(
                    rows[i].Price, rows[i].Gst, percent, rows[i].Qty,
                    out taxables[i], out gsts[i], out decimal gross, out nets[i]);
                discounts[i] = Math.Round(gross - nets[i], 2, MidpointRounding.AwayFromZero);
                items += nets[i];
                cost += Math.Round(Math.Max(0m, rows[i].Cost) * rows[i].Qty, 2, MidpointRounding.AwayFromZero);
            }

            items = Math.Round(items, 2, MidpointRounding.AwayFromZero);
            decimal offer = couponPercent > 0m
                ? CouponSaleMath.CouponOfferPercent("percent", couponPercent, couponRupees, minPurchase)
                : CouponSaleMath.CouponOfferPercent("fixed", 0m, couponRupees, minPurchase);
            CouponCheckResult check = CouponCalculations.Evaluate(
                code, !string.IsNullOrWhiteSpace(code), Today,
                new DateTime(2026, 10, 1), new DateTime(2026, 10, 31),
                true, minPurchase, couponRupees, items, couponPercent);
            if (check.Applied && offer > 0m)
            {
                items = 0m;
                for (int i = 0; i < n; i++)
                {
                    decimal percent = rows[i].ManualRow
                        ? CouponSaleMath.LinePercent(rows[i].Auto, rows[i].Manual, rows[i].Reward, true)
                        : CouponSaleMath.CouponLinePercent(offer, rows[i].Reward);
                    ReturnCalculations.CalculateLineAmounts(
                        rows[i].Price, rows[i].Gst, percent, rows[i].Qty,
                        out taxables[i], out gsts[i], out decimal gross, out nets[i]);
                    discounts[i] = Math.Round(gross - nets[i], 2, MidpointRounding.AwayFromZero);
                    items += nets[i];
                }

                items = Math.Round(items, 2, MidpointRounding.AwayFromZero);
            }

            decimal applied = check.Applied && offer <= 0m ? check.AppliedDiscount : 0m;
            decimal eligible = 0m;
            int[] qty = new int[n];
            for (int i = 0; i < n; i++)
            {
                if (rows[i].ManualRow)
                    qty[i] = 0;
                else
                {
                    qty[i] = rows[i].Qty;
                    eligible += nets[i];
                }
            }
            applied = CouponCalculations.ClampRupeeDiscount(applied, eligible);
            decimal[] shares = CouponCalculations.AllocateEvenByItem(applied, qty, nets);

            decimal tax = 0m;
            decimal gst = 0m;
            decimal net = 0m;
            decimal couponUsed = 0m;
            var savedNets = new decimal[n];
            var savedTax = new decimal[n];
            var savedGst = new decimal[n];
            var savedDisc = new decimal[n];
            var savedShares = new decimal[n];
            for (int i = 0; i < n; i++)
            {
                CouponCalculations.CouponAdjustedLine line = CouponCalculations.AddCouponToLine(
                    discounts[i], taxables[i], gsts[i], nets[i], shares[i]);
                savedNets[i] = line.NetAmount;
                savedTax[i] = line.TaxableAmount;
                savedGst[i] = line.GstAmount;
                savedDisc[i] = line.DiscountAmount;
                savedShares[i] = line.CouponShare;
                tax += line.TaxableAmount;
                gst += line.GstAmount;
                net += line.NetAmount;
                couponUsed += line.CouponShare;
            }

            return new Saved
            {
                ItemsBeforeCoupon = items,
                Payable = Math.Round(net, 2, MidpointRounding.AwayFromZero),
                Coupon = Math.Round(couponUsed, 2, MidpointRounding.AwayFromZero),
                Taxable = Math.Round(tax, 2, MidpointRounding.AwayFromZero),
                Gst = Math.Round(gst, 2, MidpointRounding.AwayFromZero),
                Cost = Math.Round(cost, 2, MidpointRounding.AwayFromZero),
                Nets = savedNets,
                Shares = savedShares,
                Taxables = savedTax,
                Gsts = savedGst,
                Discounts = savedDisc
            };
        }

        private static void Agree(Saved bill, bool cash)
        {
            Assert.Equal(bill.Payable, bill.Taxable + bill.Gst);
            Assert.Equal(bill.Payable, CouponCalculations.PayableAfterCoupon(bill.ItemsBeforeCoupon, bill.Coupon));
            decimal reported = CouponCalculations.ReportedBilledSale(bill.Payable, bill.Coupon, couponInsideLineNets: true);
            Assert.Equal(bill.Payable, reported);
            Assert.Equal(bill.Payable, SellingCalculations.BilledSaleTotal(reported));
            Assert.Equal(bill.Payable, CouponCalculations.Profit(reported, bill.Cost) + bill.Cost);
            Assert.Equal(cash ? bill.Payable : 0m, ClosingCashCalculations.CashBillContribution(reported));
        }

        [Fact]
        public void AutoManualRewardAndCoupon_ReceiptReturnRevenueAndClosingMatch()
        {
            var lines = new[]
            {
                new Row { Price = 800m, Qty = 1, Auto = 10m, Reward = 10m, Cost = 200m },
                new Row { Price = 700m, Qty = 1, Manual = 20m, ManualRow = true, Reward = 10m, Cost = 150m }
            };

            Saved bill = Save(lines, "SAVE100", 100m, minPurchase: 1000m);
            Assert.Equal(1200m, bill.ItemsBeforeCoupon);
            Assert.Equal(0m, bill.Coupon);
            Assert.Equal(640m, bill.Nets[0]);
            Assert.Equal(560m, bill.Nets[1]);
            Assert.Equal(1200m, bill.Payable);
            Assert.Equal(850m, CouponCalculations.Profit(bill.Payable, bill.Cost));
            Agree(bill, cash: true);

            ReceiptBillBreakdown.Totals steps = ReceiptBillBreakdown.Build(
                new[]
                {
                    new ReceiptBillBreakdown.Line(800m, 1, 10m, 0m, 10m, false),
                    new ReceiptBillBreakdown.Line(700m, 1, 10m, 0m, 10m, false)
                },
                0m);
            Assert.Equal(1500m, steps.NetTotal);
            Assert.Equal(150m, steps.DiscountRupees);
            Assert.Equal(0m, steps.ManualRupees);
            Assert.Equal(150m, steps.RewardRupees);
            Assert.Equal(0m, steps.CouponRupees);
            Assert.Equal(1200m, steps.GrandTotal);

            string held = CouponSaleMath.RememberHoldCoupon("  save100 ");
            Saved resumed = Save(lines, held, 100m, minPurchase: 1000m);
            Assert.Equal(bill.Payable, resumed.Payable);
            Assert.Equal(bill.Nets, resumed.Nets);

            lines[0].Reward = 0m;
            lines[1].Reward = 0m;
            Saved rewardOff = Save(lines, "SAVE100", 100m, minPurchase: 1000m);
            Assert.Equal(1280m, rewardOff.ItemsBeforeCoupon);
            Assert.Equal(1280m, rewardOff.Payable);
            Assert.Equal(930m, CouponCalculations.Profit(rewardOff.Payable, rewardOff.Cost));
            Agree(rewardOff, cash: true);

            Assert.Equal(640m, ReturnCalculations.CalculateLineRefund(1, 0, bill.Nets[0], 1));
            ReturnLineResult half = ReturnCalculations.ApplyReturn(
                1, 0, 1, 800m, bill.Discounts[0], bill.Taxables[0], bill.Gsts[0], bill.Nets[0]);
            Assert.Equal(640m, half.Refund);
            Assert.Equal(0m, half.NewNetAmount);
            decimal leftSale = CouponCalculations.ReportedBilledSale(bill.Nets[1], 0m, true);
            Assert.Equal(560m, leftSale);
            Assert.Equal(1200m, half.Refund + leftSale);
            Assert.Equal(0m, ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Cash", half.Refund, Today, Today, "Cash"));
            Assert.Equal(560m, ClosingCashCalculations.CashBillContribution(leftSale));
            Assert.Equal(-640m, ClosingCashCalculations.SettlementEffectOnDrawer(
                "refund", "Cash", half.Refund, Today, Today.AddDays(-1), "Cash"));
        }

        [Fact]
        public void MallStacksWithReward_ManualMallDropsReward_ThenCoupon()
        {
            decimal stacked = CouponSaleMath.BillDiscountPercent(0m, 15m, 10m, rewardOn: true, mallIsManual: false);
            Assert.Equal(25m, stacked);
            Saved mallAndReward = Save(
                new[] { new Row { Price = 1000m, Qty = 1, Auto = stacked, Cost = 400m } },
                "SAVE", 100m);
            Assert.Equal(750m, mallAndReward.ItemsBeforeCoupon);
            Assert.Equal(650m, mallAndReward.Payable);
            Assert.Equal(250m, CouponCalculations.Profit(mallAndReward.Payable, mallAndReward.Cost));
            Agree(mallAndReward, cash: true);

            decimal manualMall = CouponSaleMath.BillDiscountPercent(0m, 15m, 10m, rewardOn: true, mallIsManual: true);
            Assert.Equal(15m, manualMall);
            Saved mallOnly = Save(
                new[] { new Row { Price = 1000m, Qty = 1, Manual = manualMall, ManualRow = true, Cost = 400m } },
                "SAVE", 100m);
            Assert.Equal(850m, mallOnly.ItemsBeforeCoupon);
            Assert.Equal(850m, mallOnly.Payable);
            Agree(mallOnly, cash: true);

            decimal mallZero = CouponSaleMath.BillDiscountPercent(0m, 0m, 10m, rewardOn: true, mallIsManual: false);
            Saved sameAsReward = Save(
                new[] { new Row { Price = 1000m, Qty = 1, Auto = mallZero, Cost = 400m } },
                "DIWALI", 100m);
            Assert.Equal(800m, sameAsReward.Payable);
            Agree(sameAsReward, cash: true);

            CouponSaleMath.BillOut online = CouponSaleMath.Settle(
                new[] { new CouponSaleMath.LineIn { Price = 1000m, Qty = 1, DiscountPercent = mallZero, CostPerUnit = 400m } },
                "DIWALI",
                100m,
                cashBill: false);
            Assert.Equal(800m, online.Payable);
            Assert.Equal(800m, online.RevenueSales);
            Assert.Equal(0m, online.ClosingCash);
        }

        [Fact]
        public void SpecialPercentCoupon_IsOnlyThatPercent_ReturnUsesTheSameNet()
        {
            Assert.Equal(20m, CouponSaleMath.CouponOfferPercent("percent", 20m, 0m, 0m));
            Assert.Equal(10m, CouponSaleMath.CouponOfferPercent("fixed", 0m, 100m, 1000m));
            Assert.Equal(0m, CouponSaleMath.CouponOfferPercent("fixed", 0m, 100m, 0m));
            Assert.Equal(15m, CouponSaleMath.CouponLinePercent(10m, 5m));

            // Coupon percent replaces mall. Reward on this row is 0, so the line is 20%.
            Saved bill = Save(
                new[] { new Row { Price = 1000m, Qty = 2, Auto = 20m, Cost = 300m } },
                "VIP20",
                0m);
            Assert.Equal(1600m, bill.ItemsBeforeCoupon);
            Assert.Equal(0m, bill.Coupon);
            Assert.Equal(1600m, bill.Payable);
            Assert.Equal(800m, bill.Nets[0] / 2m);
            Assert.Equal(800m, ReturnCalculations.CalculateLineRefund(2, 0, bill.Nets[0], 1));
            ReturnLineResult one = ReturnCalculations.ApplyReturn(
                2, 0, 1, 2000m, bill.Discounts[0], bill.Taxables[0], bill.Gsts[0], bill.Nets[0]);
            Assert.Equal(800m, one.Refund);
            Assert.Equal(800m, one.NewNetAmount);
            Assert.Equal(1600m, one.Refund + one.NewNetAmount);

            // ₹100 off on ₹1000 is 10%. It replaces the 10% mall, so the nets stay and no extra rupees are cut.
            Saved fixedCoupon = Save(
                new[]
                {
                    new Row { Price = 1000m, Qty = 2, Auto = 10m, Cost = 300m },
                    new Row { Price = 500m, Qty = 1, Auto = 10m, Cost = 100m }
                },
                "SAVE100",
                100m,
                minPurchase: 1000m);
            Assert.Equal(2250m, fixedCoupon.ItemsBeforeCoupon);
            Assert.Equal(0m, fixedCoupon.Coupon);
            Assert.Equal(2250m, fixedCoupon.Payable);
            Assert.Equal(0m, fixedCoupon.Shares[0] + fixedCoupon.Shares[1]);
        }

        [Fact]
        public void PercentCouponAndGst_PartialReturnKeepsTaxAndPaidAmount()
        {
            Saved bill = Save(
                new[] { new Row { Price = 1180m, Qty = 2, Gst = 18m, Manual = 10m, ManualRow = true, Reward = 5m, Cost = 400m } },
                "GST20", 0m, couponPercent: 20m);

            Assert.Equal(25m, CouponSaleMath.CouponLinePercent(20m, 5m));
            Assert.Equal(2124m, bill.ItemsBeforeCoupon);
            Assert.Equal(0m, bill.Coupon);
            Assert.Equal(2124m, bill.Payable);
            Assert.Equal(bill.Payable, bill.Taxable + bill.Gst);
            Agree(bill, cash: true);

            ReturnLineResult one = ReturnCalculations.ApplyReturn(
                2, 0, 1, 2360m, bill.Discounts[0], bill.Taxables[0], bill.Gsts[0], bill.Nets[0]);
            Assert.Equal(1062m, one.Refund);
            Assert.Equal(1062m, one.NewNetAmount);
            Assert.Equal(one.NewNetAmount, one.NewTaxableAmount + one.NewGstAmount);
            Assert.Equal(2124m, one.Refund + one.NewNetAmount);
            Assert.Equal(1062m, CouponCalculations.ReportedBilledSale(one.NewNetAmount, 0m, true));
        }

        [Fact]
        public void OldBill_CouponOutsideLines_IsCutOnceOnReturnAndRevenue()
        {
            decimal items = 2000m;
            decimal coupon = 100m;
            decimal paid = CouponCalculations.ReportedBilledSale(items, coupon, couponInsideLineNets: false);
            Assert.Equal(1900m, paid);
            Assert.Equal(1900m, SellingCalculations.BilledSaleTotal(paid));
            Assert.Equal(1900m, ClosingCashCalculations.CashBillContribution(paid));

            decimal[] shares = ReturnCalculations.AllocateCouponShares(coupon, items, new[] { 1000m });
            decimal cashBack = ReturnCalculations.RefundAfterCoupon(1000m, shares[0]);
            decimal couponLeft = ReturnCalculations.RemainingCouponAfterReturn(coupon, shares[0]);
            decimal stillOnBill = CouponCalculations.ReportedBilledSale(1000m, couponLeft, false);
            Assert.Equal(950m, cashBack);
            Assert.Equal(950m, stillOnBill);
            Assert.Equal(1900m, cashBack + stillOnBill);
        }
    }
}
