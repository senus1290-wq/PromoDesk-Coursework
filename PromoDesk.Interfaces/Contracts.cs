using System;
using System.Collections.Generic;
using PromoDesk.Domain;
namespace PromoDesk.Interfaces
{
    public sealed class DailyRow
    {
        public string Manager { get; set; }
        public string Seller { get; set; }
        public string Product { get; set; }
        public string Sku { get; set; }
        public int Orders { get; set; }
        public int Purchased { get; set; }
        public int Reviews { get; set; }
        public int Positive { get; set; }
        public int Payouts { get; set; }
        public int Cancelled { get; set; }
        public int Returned { get; set; }
        public decimal Paid { get; set; }
        public decimal Fee { get; set; }
    }
    public sealed class Funds
    {
        public int Used { get; set; }
        public decimal Reserved { get; set; }
        public decimal Paid { get; set; }
        public decimal Available { get; set; }
    }
    public sealed class Projection
    {
        public decimal Unit { get; set; }
        public decimal Required { get; set; }
        public int Covered { get; set; }
        public decimal Shortage { get; set; }
        public decimal Total { get; set; }
    }
    public interface IPromoService
    {
        Snapshot Load();
        Projection Plan(Campaign campaign);
        DateTime Today { get; }
        void Publish(int employeeId, Campaign campaign);
        void Register(int employeeId, int campaignId, string buyer, string orderNo, decimal paidPrice);
        void Advance(int employeeId, int claimId, Step target, string detail, int? stars = null);
        decimal Estimate(decimal price, decimal rate);
        Funds Totals(Snapshot data, Campaign campaign);
        List<DailyRow> Daily(Snapshot data, DateTime day);
    }
}
