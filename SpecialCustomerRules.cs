using System;

namespace BubbyPlanetShowroom
{
    /// <summary>
    /// Master-admin overrides for reward progress and the 7-day return window.
    /// The window rule matches Return: bill date counts, and the 8th elapsed day is closed.
    /// </summary>
    public static class SpecialCustomerRules
    {
        public static bool IsWithinReturnWindow(DateTime orderDate, DateTime asOf)
        {
            double elapsedDays = (asOf.Date - orderDate.Date).TotalDays;
            return elapsedDays < 8;
        }

        public static bool CanProcessReturn(DateTime orderDate, DateTime asOf, bool specialWindowOpen)
        {
            return specialWindowOpen || IsWithinReturnWindow(orderDate, asOf);
        }

        public static int DaysSinceBill(DateTime orderDate, DateTime asOf)
        {
            int days = (int)(asOf.Date - orderDate.Date).TotalDays;
            return days < 0 ? 0 : days;
        }

        public static string ReturnWindowLabel(DateTime orderDate, DateTime asOf, bool specialWindowOpen)
        {
            bool within = IsWithinReturnWindow(orderDate, asOf);
            if (specialWindowOpen && !within)
                return "Special open";
            if (specialWindowOpen)
                return "Open + special";
            return within ? "Open" : "Closed";
        }

        public static bool IsRewardMobile(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone) || phone.Length != 10)
                return false;

            foreach (char ch in phone)
            {
                if (!char.IsDigit(ch))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Manual reward clears every bill up to the customer's latest order.
        /// A reset only does something when a later bill still sits past the last reward cutoff.
        /// </summary>
        public static bool CanResetReward(int currentLastOrderId, int latestOrderId)
        {
            return latestOrderId > 0 && latestOrderId > currentLastOrderId;
        }

        public static bool IsManualRewardPercent(decimal percent)
        {
            return percent > 0m && percent <= 100m;
        }
    }
}
