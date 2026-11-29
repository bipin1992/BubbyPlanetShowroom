using System;

namespace BubbyPlanetShowroom
{
    public sealed class ClosingCashBillLine
    {
        public int OrderId { get; set; }
        public string Kind { get; set; } = "";
        public DateTime At { get; set; }
        public decimal Amount { get; set; }
    }
}
