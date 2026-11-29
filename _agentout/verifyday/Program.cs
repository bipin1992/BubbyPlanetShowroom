using System.Globalization;
using System.Text;
using MySql.Data.MySqlClient;
using BubbyPlanetShowroom;

var day = new DateTime(2026, 10, 25);
var next = day.AddDays(1);
const string cs = "server=localhost;user=root;password=;database=showroom_db;Allow User Variables=True;";

using var conn = new MySqlConnection(cs);
conn.Open();
using (var tz = new MySqlCommand("SET time_zone = '+05:30'", conn))
    tz.ExecuteNonQuery();

DateTime serverNow;
using (var cmd = new MySqlCommand("SELECT NOW()", conn))
    serverNow = Convert.ToDateTime(cmd.ExecuteScalar());

var orders = LoadOrders(conn, day, next);
var lines = LoadLines(conn, orders.Select(o => o.Id).ToList());
var returns = LoadReturns(conn, day, next);
var returnItems = LoadReturnItems(conn, returns.Select(r => r.Id).ToList());
var settlements = LoadSettlements(conn, day, next);
var closing = LoadClosing(conn, day);
var prev = LoadPreviousClosing(conn, day);
var movements = LoadMovements(conn, day);

var sb = new StringBuilder();
sb.AppendLine("SERVER_NOW\t" + serverNow.ToString("yyyy-MM-dd HH:mm:ss"));
sb.AppendLine("DAY\t" + day.ToString("yyyy-MM-dd"));
sb.AppendLine("ORDERS\t" + orders.Count);
sb.AppendLine("RETURNS_TODAY\t" + returns.Count);
sb.AppendLine("SETTLEMENTS_TODAY\t" + settlements.Count);

decimal revSales = 0, revCost = 0, revProfit = 0;
int revOrders = 0, revQty = 0;
decimal cashBills = 0, onlineBills = 0;
int cashCount = 0, onlineCount = 0;
int issueCount = 0;
var issues = new List<string>();

sb.AppendLine("BILLS");
foreach (var order in orders.OrderBy(o => o.At).ThenBy(o => o.Id))
{
    var billLines = lines.Where(l => l.OrderId == order.Id).OrderBy(l => l.Id).ToList();
    decimal sumNet = 0, sumGross = 0, sumTaxable = 0, sumGst = 0, sumDisc = 0, sumShare = 0, sumCost = 0;
    int qtyLeft = 0, qtySold = 0, qtyBack = 0;
    var flags = new List<string>();

    if (billLines.Count == 0)
        flags.Add("no-lines");

    foreach (var line in billLines)
    {
        qtySold += line.Qty;
        qtyBack += line.ReturnQty;
        int left = Math.Max(0, line.Qty - line.ReturnQty);
        qtyLeft += left;
        sumNet += line.Net;
        sumGross += line.Gross;
        sumTaxable += line.Taxable;
        sumGst += line.Gst;
        sumDisc += line.Discount;
        sumShare += line.Share;
        sumCost += Round2(line.Cost * left);

        if (line.ReturnQty > line.Qty)
            flags.Add($"line {line.Id} return>{line.Qty}");
        if (line.ReturnQty < 0 || line.Qty <= 0)
            flags.Add($"line {line.Id} bad qty");

        decimal parts = Round2(line.Taxable + line.Gst);
        if (parts != line.Net)
            flags.Add($"line {line.Id} taxable+gst {parts} != net {line.Net}");

        decimal rebuilt = Round2(line.Discount + line.Net);
        if (line.Gross != 0 || line.Net != 0)
        {
            if (Math.Abs(rebuilt - line.Gross) > 0.02m)
                flags.Add($"line {line.Id} discount+net {rebuilt} != gross {line.Gross}");
        }

        if (line.ReturnQty == 0)
        {
            decimal gstPercent = line.Taxable > 0 ? Round2(line.Gst / line.Taxable * 100m) : line.ItemGst;
            ReturnCalculations.CalculateLineAmounts(
                line.Price, gstPercent, line.DiscountPercent, line.Qty,
                out decimal taxable, out decimal gst, out decimal gross, out decimal netBefore);
            if (Math.Abs(gross - line.Gross) > 0.02m)
                flags.Add($"line {line.Id} price*qty {gross} != gross {line.Gross}");

            var adjusted = CouponCalculations.AddCouponToLine(
                Round2(gross - netBefore), taxable, gst, netBefore, line.Share);
            if (Math.Abs(adjusted.NetAmount - line.Net) > 0.05m)
                flags.Add($"line {line.Id} formula net {adjusted.NetAmount} != stored {line.Net} (pct {line.DiscountPercent} share {line.Share})");
            if (line.Share > netBefore + 0.01m)
                flags.Add($"line {line.Id} coupon share {line.Share} > net before coupon {netBefore}");
        }
        else if (line.Qty > line.ReturnQty && line.Net < 0)
        {
            flags.Add($"line {line.Id} negative remaining net");
        }
    }

    sumNet = Round2(sumNet);
    sumGross = Round2(sumGross);
    sumTaxable = Round2(sumTaxable);
    sumGst = Round2(sumGst);
    sumDisc = Round2(sumDisc);
    sumShare = Round2(sumShare);
    sumCost = Round2(sumCost);

    bool inside = order.CouponAllocated;
    decimal billed = CouponCalculations.ReportedBilledSale(sumNet, order.CouponDiscount, inside);
    decimal profit = CouponCalculations.Profit(billed, sumCost);

    if (Math.Abs(order.Subtotal - sumTaxable) > 0.05m)
        flags.Add($"subtotal {order.Subtotal} != lines {sumTaxable}");
    if (Math.Abs(order.Tax - sumGst) > 0.05m)
        flags.Add($"tax {order.Tax} != lines {sumGst}");
    if (Math.Abs(order.Grand - sumNet) > 0.05m)
        flags.Add($"grand {order.Grand} != line nets {sumNet}");
    if (Math.Abs(order.TotalDiscount - sumDisc) > 0.05m)
        flags.Add($"header discount {order.TotalDiscount} != lines {sumDisc}");

    if (inside && order.CouponDiscount > 0 && Math.Abs(sumShare - order.CouponDiscount) > 0.05m && qtyBack == 0)
        flags.Add($"coupon shares {sumShare} != coupon_discount {order.CouponDiscount}");

    if (!inside && order.CouponDiscount > 0)
    {
        decimal payable = CouponCalculations.BilledSale(sumNet, order.CouponDiscount);
        if (Math.Abs(order.Grand - payable) > 0.05m && Math.Abs(order.Grand - sumNet) > 0.05m)
            flags.Add($"old coupon bill grand {order.Grand} payable {payable} nets {sumNet}");
    }

    revSales += billed;
    revCost += sumCost;
    revProfit += profit;
    revQty += qtyLeft;
    if (billed > 0 || sumCost > 0)
        revOrders++;

    bool cash = IsCash(order.Pay);
    if (cash)
    {
        cashBills += billed;
        cashCount++;
    }
    else
    {
        onlineBills += billed;
        onlineCount++;
    }

    if (flags.Count > 0)
        issueCount++;

    sb.Append("BILL\t")
        .Append(order.Id).Append('\t')
        .Append(order.At.ToString("HH:mm")).Append('\t')
        .Append(order.Pay).Append('\t')
        .Append(Csv(order.Customer)).Append('\t')
        .Append(order.Phone).Append('\t')
        .Append(billLines.Count).Append('\t')
        .Append(qtySold).Append('\t')
        .Append(qtyBack).Append('\t')
        .Append(qtyLeft).Append('\t')
        .Append(M(sumGross)).Append('\t')
        .Append(M(sumDisc)).Append('\t')
        .Append(order.CouponCode).Append('\t')
        .Append(M(order.CouponDiscount)).Append('\t')
        .Append(order.CouponAllocated ? 1 : 0).Append('\t')
        .Append(M(sumShare)).Append('\t')
        .Append(M(billed)).Append('\t')
        .Append(M(sumCost)).Append('\t')
        .Append(M(profit)).Append('\t')
        .Append(M(order.Grand)).Append('\t')
        .Append(order.By).Append('\t')
        .Append(string.Join(" | ", flags))
        .AppendLine();

    foreach (var f in flags)
        issues.Add("#" + order.Id + " " + f);
}

revSales = Round2(revSales);
revCost = Round2(revCost);
revProfit = Round2(revProfit);
cashBills = Round2(cashBills);
onlineBills = Round2(onlineBills);

sb.AppendLine("REVENUE\t" + M(revSales) + "\t" + M(revCost) + "\t" + M(revProfit) + "\t" + revOrders + "\t" + revQty);
sb.AppendLine("PAY\tCash " + cashCount + " " + M(cashBills) + "\tOnline " + onlineCount + " " + M(onlineBills));

sb.AppendLine("RETURNS");
decimal returnRefund = 0;
foreach (var ret in returns.OrderBy(r => r.At))
{
    var items = returnItems.Where(i => i.ReturnId == ret.Id).ToList();
    decimal itemSum = Round2(items.Sum(i => i.Refund));
    int itemQty = items.Sum(i => i.Qty);
    var flags = new List<string>();
    if (Math.Abs(itemSum - ret.Total) > 0.05m)
        flags.Add($"header refund {ret.Total} != items {itemSum}");
    returnRefund += ret.Total;
    var order = orders.FirstOrDefault(o => o.Id == ret.OrderId);
    string who = order == null ? ("order " + ret.OrderId) : order.Customer;
    sb.Append("RET\t").Append(ret.Id).Append('\t').Append(ret.OrderId).Append('\t')
        .Append(ret.At.ToString("HH:mm")).Append('\t').Append(Csv(who)).Append('\t')
        .Append(itemQty).Append('\t').Append(M(ret.Total)).Append('\t').Append(M(itemSum)).Append('\t')
        .Append(Csv(ret.Reason)).Append('\t').Append(string.Join(" | ", flags)).AppendLine();
    foreach (var item in items)
    {
        sb.Append("RETITEM\t").Append(ret.Id).Append('\t').Append(item.DetailId).Append('\t')
            .Append(item.Qty).Append('\t').Append(M(item.Refund)).Append('\t').Append(Csv(item.Name)).AppendLine();
    }
    foreach (var f in flags)
        issues.Add("return " + ret.Id + " " + f);
}

sb.AppendLine("RETURN_TOTAL\t" + M(Round2(returnRefund)));

sb.AppendLine("SETTLEMENTS");
decimal drawerExtra = 0;
foreach (var s in settlements.OrderBy(x => x.At))
{
    var order = FindOrder(conn, s.OrderId);
    decimal effect = ClosingCashCalculations.SettlementEffectOnDrawer(
        s.Type, s.Pay, s.Amount, day, order?.At, order?.Pay ?? "");
    drawerExtra += effect;
    sb.Append("SET\t").Append(s.Id).Append('\t').Append(s.OrderId).Append('\t')
        .Append(s.At.ToString("HH:mm")).Append('\t').Append(s.Type).Append('\t').Append(s.Pay).Append('\t')
        .Append(M(s.Amount)).Append('\t').Append(M(effect)).Append('\t')
        .Append(order == null ? "" : order.At.ToString("yyyy-MM-dd")).Append('\t')
        .Append(order?.Pay ?? "").Append('\t').Append(Csv(order?.Customer ?? "")).AppendLine();
}
drawerExtra = Round2(drawerExtra);
decimal liveCash = Round2(cashBills + drawerExtra);
sb.AppendLine("DRAWER_EXTRA\t" + M(drawerExtra));
sb.AppendLine("LIVE_CASH\t" + M(liveCash));

if (prev != null)
    sb.AppendLine("PREV_CLOSE\t" + prev.Date.ToString("yyyy-MM-dd") + "\t" + M(prev.Left) + "\t" + M(prev.CashSales) + "\t" + M(prev.Owner));
else
    sb.AppendLine("PREV_CLOSE\tnone");

if (closing == null)
{
    sb.AppendLine("CLOSING\tnone");
}
else
{
    decimal opening = closing.Opening;
    decimal cashIn = closing.CashIn;
    decimal cashOut = closing.CashOut;
    decimal counter = ClosingCashCalculations.CounterTotal(opening, closing.CashSales, cashIn, cashOut);
    decimal shownDiff = ClosingCashCalculations.ShownDifference(counter, closing.Left, closing.Owner);
    decimal actualDiff = ClosingCashCalculations.ActualDifference(counter, closing.Left, closing.Owner);
    var flags = new List<string>();
    if (Math.Abs(closing.CashSales - liveCash) > 0.05m)
        flags.Add($"saved cash sales {closing.CashSales} != live {liveCash}");
    if (prev != null && Math.Abs(opening - prev.Left) > 0.05m)
        flags.Add($"opening {opening} != previous leftover {prev.Left}");
    if (Math.Abs(closing.InHand - counter) > 0.05m)
        flags.Add($"in hand {closing.InHand} != opening+sales+in-out {counter}");
    if (Math.Abs(closing.Available - (counter - cashOut)) > 0.05m && Math.Abs(closing.Available - counter) > 0.05m)
        flags.Add($"available {closing.Available} counter {counter} out {cashOut}");
    if (Math.Abs(closing.Difference - shownDiff) > 0.05m && Math.Abs(closing.Difference - actualDiff) > 0.05m)
        flags.Add($"saved difference {closing.Difference} shown {shownDiff} actual {actualDiff}");

    sb.Append("CLOSING\t").Append(M(opening)).Append('\t').Append(M(closing.CashSales)).Append('\t')
        .Append(M(cashIn)).Append('\t').Append(M(cashOut)).Append('\t')
        .Append(M(closing.Left)).Append('\t').Append(M(closing.Owner)).Append('\t')
        .Append(M(closing.InHand)).Append('\t').Append(M(counter)).Append('\t')
        .Append(M(shownDiff)).Append('\t').Append(M(closing.Difference)).Append('\t')
        .Append(closing.Closed ? 1 : 0).Append('\t').Append(Csv(closing.Note)).Append('\t')
        .Append(string.Join(" | ", flags)).AppendLine();
    foreach (var f in flags)
        issues.Add("closing " + f);
}

sb.AppendLine("MOVEMENTS");
foreach (var m in movements)
    sb.Append("MOVE\t").Append(m.Type).Append('\t').Append(M(m.Amount)).Append('\t').Append(Csv(m.Reason)).AppendLine();

sb.AppendLine("ISSUES\t" + issues.Count);
foreach (var issue in issues)
    sb.AppendLine("ISSUE\t" + issue);

sb.AppendLine("RETURNED_LINES");
foreach (var line in lines.Where(l => l.ReturnQty > 0))
{
    sb.Append("RLINE\t").Append(line.OrderId).Append('\t').Append(line.Id).Append('\t')
        .Append(line.Qty).Append('\t').Append(line.ReturnQty).Append('\t')
        .Append(M(line.Price)).Append('\t').Append(M(line.Gross)).Append('\t')
        .Append(line.DiscountPercent.ToString("0.####", CultureInfo.InvariantCulture)).Append('\t')
        .Append(M(line.Discount)).Append('\t').Append(M(line.Net)).Append('\t')
        .Append(M(line.Share)).Append('\t').Append(Csv(line.Name)).AppendLine();
}

using (var cmd = new MySqlCommand(@"
SELECT r.id, r.order_id, r.total_refund, r.return_date
FROM inv_returns r
WHERE r.order_id IN (" + string.Join(",", orders.Select(o => o.Id)) + @")", conn))
using (var reader = cmd.ExecuteReader())
{
    while (reader.Read())
        sb.Append("ANYRET\t").Append(reader.GetInt32(0)).Append('\t').Append(reader.GetInt32(1)).Append('\t')
            .Append(reader.GetDecimal(2)).Append('\t').Append(reader.GetDateTime(3).ToString("yyyy-MM-dd HH:mm")).AppendLine();
}

using (var cmd = new MySqlCommand(@"
SELECT d.order_id, d.id, d.qty, IFNULL(d.return_qty,0), d.selling_price, d.gross_amount,
       IFNULL(d.discount_percent,0), d.discount_amount, d.net_amount, IFNULL(d.coupon_share,0),
       IFNULL(i.item_name,''), IFNULL(i.cost_price,0), IFNULL(d.is_exchange,0)
FROM inv_order_details d
LEFT JOIN inv_items_master i ON i.id = d.item_id
WHERE d.order_id IN (1643,1651,1653,1654)
ORDER BY d.order_id, d.id", conn))
using (var reader = cmd.ExecuteReader())
{
    while (reader.Read())
    {
        sb.Append("DLINE\t").Append(reader.GetInt32(0)).Append('\t').Append(reader.GetInt32(1)).Append('\t')
            .Append(reader.GetInt32(2)).Append('\t').Append(Convert.ToInt32(reader.GetValue(3))).Append('\t')
            .Append(M(reader.GetDecimal(4))).Append('\t').Append(M(reader.GetDecimal(5))).Append('\t')
            .Append(Convert.ToDecimal(reader.GetValue(6)).ToString("0.####", CultureInfo.InvariantCulture)).Append('\t')
            .Append(M(reader.GetDecimal(7))).Append('\t').Append(M(reader.GetDecimal(8))).Append('\t')
            .Append(M(reader.GetDecimal(9))).Append('\t').Append(M(reader.GetDecimal(11))).Append('\t')
            .Append(Convert.ToInt32(reader.GetValue(12))).Append('\t')
            .Append(Csv(reader.GetString(10))).AppendLine();
    }
}

using (var cmd = new MySqlCommand(@"
SELECT return_id, order_detail_id, qty, refund_amount
FROM inv_return_items
WHERE order_detail_id IN (SELECT id FROM inv_order_details WHERE order_id IN (" + string.Join(",", orders.Select(o => o.Id)) + "))", conn))
using (var reader = cmd.ExecuteReader())
{
    while (reader.Read())
        sb.Append("RITEMANY\t").Append(reader.GetInt32(0)).Append('\t').Append(reader.GetInt32(1)).Append('\t')
            .Append(reader.GetInt32(2)).Append('\t').Append(reader.GetDecimal(3)).AppendLine();
}

using (var cmd = new MySqlCommand(@"
SELECT o.id, o.date_added, o.date_updated, IFNULL(o.payment_method,'Cash'), IFNULL(o.grand_total,0),
       TRIM(CONCAT(IFNULL(c.first_name,''),' ',IFNULL(c.sur_name,'')))
FROM inv_orders o
LEFT JOIN inv_customers c ON c.id = o.customer_id
WHERE o.date_updated >= @a AND o.date_updated < @b
  AND NOT (o.date_added >= @a AND o.date_added < @b)
ORDER BY o.id", conn))
{
    cmd.Parameters.AddWithValue("@a", day);
    cmd.Parameters.AddWithValue("@b", next);
    using var reader = cmd.ExecuteReader();
    while (reader.Read())
        sb.Append("TOUCHED\t").Append(reader.GetInt32(0)).Append('\t')
            .Append(reader.GetDateTime(1).ToString("yyyy-MM-dd HH:mm")).Append('\t')
            .Append(reader.GetDateTime(2).ToString("yyyy-MM-dd HH:mm")).Append('\t')
            .Append(reader.GetString(3)).Append('\t').Append(M(reader.GetDecimal(4))).Append('\t')
            .Append(Csv(reader.GetString(5))).AppendLine();
}

Console.Write(sb.ToString());

static bool IsCash(string pay) =>
    string.Equals(string.IsNullOrWhiteSpace(pay) ? "Cash" : pay.Trim(), "Cash", StringComparison.OrdinalIgnoreCase);

static decimal Round2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
static string M(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
static string Csv(string? s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

static List<OrderRow> LoadOrders(MySqlConnection conn, DateTime day, DateTime next)
{
    var list = new List<OrderRow>();
    using var cmd = new MySqlCommand(@"
SELECT o.id, o.date_added, IFNULL(o.payment_method,'Cash'), IFNULL(o.created_by,''),
       IFNULL(o.subtotal,0), IFNULL(o.total_discount,0), IFNULL(o.total_tax,0), IFNULL(o.grand_total,0),
       IFNULL(o.coupon_discount,0), IFNULL(o.coupon_code,''), IFNULL(o.coupon_allocated,0),
       TRIM(CONCAT(IFNULL(c.first_name,''),' ',IFNULL(c.sur_name,''))), IFNULL(c.phone,'')
FROM inv_orders o
LEFT JOIN inv_customers c ON c.id = o.customer_id
WHERE o.date_added >= @a AND o.date_added < @b
ORDER BY o.date_added, o.id", conn);
    cmd.Parameters.AddWithValue("@a", day);
    cmd.Parameters.AddWithValue("@b", next);
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        list.Add(new OrderRow
        {
            Id = r.GetInt32(0),
            At = r.GetDateTime(1),
            Pay = r.GetString(2),
            By = r.GetString(3),
            Subtotal = r.GetDecimal(4),
            TotalDiscount = r.GetDecimal(5),
            Tax = r.GetDecimal(6),
            Grand = r.GetDecimal(7),
            CouponDiscount = r.GetDecimal(8),
            CouponCode = r.GetString(9),
            CouponAllocated = r.GetInt32(10) != 0,
            Customer = r.GetString(11),
            Phone = r.GetString(12)
        });
    }
    return list;
}

static List<LineRow> LoadLines(MySqlConnection conn, List<int> ids)
{
    var list = new List<LineRow>();
    if (ids.Count == 0)
        return list;
    string inList = string.Join(",", ids);
    using var cmd = new MySqlCommand($@"
SELECT d.id, d.order_id, d.qty, IFNULL(d.return_qty,0), d.selling_price, d.gross_amount,
       IFNULL(d.discount_percent,0), d.discount_amount, d.taxable_amount, d.gst_amount, d.net_amount,
       IFNULL(d.coupon_share,0), IFNULL(d.is_exchange,0),
       IFNULL(i.item_name,''), IFNULL(i.cost_price,0), IFNULL(i.GST,0)
FROM inv_order_details d
LEFT JOIN inv_items_master i ON i.id = d.item_id
WHERE d.order_id IN ({inList})", conn);
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        list.Add(new LineRow
        {
            Id = r.GetInt32(0),
            OrderId = r.GetInt32(1),
            Qty = r.GetInt32(2),
            ReturnQty = Convert.ToInt32(r.GetValue(3)),
            Price = r.GetDecimal(4),
            Gross = r.GetDecimal(5),
            DiscountPercent = Convert.ToDecimal(r.GetValue(6)),
            Discount = r.GetDecimal(7),
            Taxable = r.GetDecimal(8),
            Gst = r.GetDecimal(9),
            Net = r.GetDecimal(10),
            Share = r.GetDecimal(11),
            Exchange = Convert.ToInt32(r.GetValue(12)) != 0,
            Name = r.GetString(13),
            Cost = r.GetDecimal(14),
            ItemGst = r.GetDecimal(15)
        });
    }
    return list;
}

static List<ReturnRow> LoadReturns(MySqlConnection conn, DateTime day, DateTime next)
{
    var list = new List<ReturnRow>();
    using var cmd = new MySqlCommand(@"
SELECT id, IFNULL(order_id,0), IFNULL(total_refund,0), IFNULL(return_reason,''), return_date
FROM inv_returns
WHERE return_date >= @a AND return_date < @b
ORDER BY return_date, id", conn);
    cmd.Parameters.AddWithValue("@a", day);
    cmd.Parameters.AddWithValue("@b", next);
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        list.Add(new ReturnRow
        {
            Id = r.GetInt32(0),
            OrderId = r.GetInt32(1),
            Total = r.GetDecimal(2),
            Reason = r.GetString(3),
            At = r.GetDateTime(4)
        });
    }
    return list;
}

static List<ReturnItemRow> LoadReturnItems(MySqlConnection conn, List<int> ids)
{
    var list = new List<ReturnItemRow>();
    if (ids.Count == 0)
        return list;
    string inList = string.Join(",", ids);
    using var cmd = new MySqlCommand($@"
SELECT ri.return_id, IFNULL(ri.order_detail_id,0), IFNULL(ri.qty,0), IFNULL(ri.refund_amount,0), IFNULL(i.item_name,'')
FROM inv_return_items ri
LEFT JOIN inv_items_master i ON i.id = ri.item_id
WHERE ri.return_id IN ({inList})", conn);
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        list.Add(new ReturnItemRow
        {
            ReturnId = r.GetInt32(0),
            DetailId = r.GetInt32(1),
            Qty = r.GetInt32(2),
            Refund = r.GetDecimal(3),
            Name = r.GetString(4)
        });
    }
    return list;
}

static List<SetRow> LoadSettlements(MySqlConnection conn, DateTime day, DateTime next)
{
    var list = new List<SetRow>();
    using var cmd = new MySqlCommand(@"
SELECT id, order_id, settlement_type, payment_method, amount, created_at
FROM inv_return_settlements
WHERE created_at >= @a AND created_at < @b
ORDER BY created_at, id", conn);
    cmd.Parameters.AddWithValue("@a", day);
    cmd.Parameters.AddWithValue("@b", next);
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        list.Add(new SetRow
        {
            Id = r.GetInt32(0),
            OrderId = r.GetInt32(1),
            Type = r.GetString(2),
            Pay = r.GetString(3),
            Amount = r.GetDecimal(4),
            At = r.GetDateTime(5)
        });
    }
    return list;
}

static OrderRow? FindOrder(MySqlConnection conn, int id)
{
    using var cmd = new MySqlCommand(@"
SELECT o.id, o.date_added, IFNULL(o.payment_method,'Cash'),
       TRIM(CONCAT(IFNULL(c.first_name,''),' ',IFNULL(c.sur_name,'')))
FROM inv_orders o
LEFT JOIN inv_customers c ON c.id = o.customer_id
WHERE o.id=@id", conn);
    cmd.Parameters.AddWithValue("@id", id);
    using var r = cmd.ExecuteReader();
    if (!r.Read())
        return null;
    return new OrderRow
    {
        Id = r.GetInt32(0),
        At = r.GetDateTime(1),
        Pay = r.GetString(2),
        Customer = r.GetString(3)
    };
}

static CloseRow? LoadClosing(MySqlConnection conn, DateTime day)
{
    using var cmd = new MySqlCommand(@"
SELECT opening_balance, cash_sales, other_cash_in, shop_expense, staff_advance, vendor_payment,
       bank_deposit, refund_amount, other_cash_out, counter_left_for_tomorrow, cash_given_to_owner,
       total_cash_in_hand, total_cash_out, available_before_closing, expected_owner_cash, difference_amount,
       IFNULL(note,''), IFNULL(is_shop_closed,0)
FROM daily_cash_closing
WHERE closing_date=@d
ORDER BY id DESC LIMIT 1", conn);
    cmd.Parameters.AddWithValue("@d", day.Date);
    using var r = cmd.ExecuteReader();
    if (!r.Read())
        return null;
    return new CloseRow
    {
        Opening = r.GetDecimal(0),
        CashSales = r.GetDecimal(1),
        CashIn = r.GetDecimal(2),
        Shop = r.GetDecimal(3),
        Staff = r.GetDecimal(4),
        Vendor = r.GetDecimal(5),
        Bank = r.GetDecimal(6),
        Refund = r.GetDecimal(7),
        OtherOut = r.GetDecimal(8),
        Left = r.GetDecimal(9),
        Owner = r.GetDecimal(10),
        InHand = r.GetDecimal(11),
        CashOut = r.GetDecimal(12),
        Available = r.GetDecimal(13),
        Expected = r.GetDecimal(14),
        Difference = r.GetDecimal(15),
        Note = r.GetString(16),
        Closed = r.GetInt32(17) != 0
    };
}

static PrevRow? LoadPreviousClosing(MySqlConnection conn, DateTime day)
{
    using var cmd = new MySqlCommand(@"
SELECT closing_date, counter_left_for_tomorrow, cash_sales, cash_given_to_owner
FROM daily_cash_closing
WHERE closing_date < @d
ORDER BY closing_date DESC, id DESC
LIMIT 1", conn);
    cmd.Parameters.AddWithValue("@d", day.Date);
    using var r = cmd.ExecuteReader();
    if (!r.Read())
        return null;
    return new PrevRow
    {
        Date = r.GetDateTime(0),
        Left = r.GetDecimal(1),
        CashSales = r.GetDecimal(2),
        Owner = r.GetDecimal(3)
    };
}

static List<MoveRow> LoadMovements(MySqlConnection conn, DateTime day)
{
    var list = new List<MoveRow>();
    using var cmd = new MySqlCommand(@"
SELECT movement_type, amount, reason
FROM daily_cash_movements
WHERE movement_date=@d
ORDER BY id", conn);
    cmd.Parameters.AddWithValue("@d", day.Date);
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        list.Add(new MoveRow
        {
            Type = r.GetString(0),
            Amount = r.GetDecimal(1),
            Reason = r.GetString(2)
        });
    }
    return list;
}

sealed class OrderRow
{
    public int Id;
    public DateTime At;
    public string Pay = "";
    public string By = "";
    public decimal Subtotal, TotalDiscount, Tax, Grand, CouponDiscount;
    public string CouponCode = "";
    public bool CouponAllocated;
    public string Customer = "";
    public string Phone = "";
}

sealed class LineRow
{
    public int Id, OrderId, Qty, ReturnQty;
    public decimal Price, Gross, DiscountPercent, Discount, Taxable, Gst, Net, Share, Cost, ItemGst;
    public bool Exchange;
    public string Name = "";
}

sealed class ReturnRow
{
    public int Id, OrderId;
    public decimal Total;
    public string Reason = "";
    public DateTime At;
}

sealed class ReturnItemRow
{
    public int ReturnId, DetailId, Qty;
    public decimal Refund;
    public string Name = "";
}

sealed class SetRow
{
    public int Id, OrderId;
    public string Type = "", Pay = "";
    public decimal Amount;
    public DateTime At;
}

sealed class CloseRow
{
    public decimal Opening, CashSales, CashIn, Shop, Staff, Vendor, Bank, Refund, OtherOut;
    public decimal Left, Owner, InHand, CashOut, Available, Expected, Difference;
    public string Note = "";
    public bool Closed;
}

sealed class PrevRow
{
    public DateTime Date;
    public decimal Left, CashSales, Owner;
}

sealed class MoveRow
{
    public string Type = "", Reason = "";
    public decimal Amount;
}
