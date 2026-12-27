using System;
using System.Collections.Generic;

namespace PromoDesk.Domain
{
    public enum Step { Ordered = 0, Purchased = 1, Ready = 2, Paid = 3, Cancelled = 4, Returned = 5, Reviewed = 6 }

    public sealed class Employee
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public bool IsOwner { get; set; }
    }
    public sealed class Campaign
    {
        public int Id { get; set; }
        public int ManagerId { get; set; }
        public string Seller { get; set; }
        public string Product { get; set; }
        public string Sku { get; set; }
        public string Post { get; set; }
        public DateTime Published { get; set; }
        public decimal Price { get; set; }
        public decimal Rate { get; set; }
        public decimal Budget { get; set; }
        public decimal Fee { get; set; }
        public int Slots { get; set; }
    }
    public sealed class Claim
    {
        public int Id { get; set; }
        public int CampaignId { get; set; }
        public string Buyer { get; set; }
        public string OrderNo { get; set; }
        public decimal PaidPrice { get; set; }
        public decimal Amount { get; set; }
        public Step State { get; set; }
        public DateTime Created { get; set; }
        public string PurchaseProof { get; set; }
        public string ReviewProof { get; set; }
        public int? Stars { get; set; }
        public string Receipt { get; set; }
        public string Reason { get; set; }
    }
    public sealed class Movement
    {
        public int ClaimId { get; set; }
        public int EmployeeId { get; set; }
        public Step State { get; set; }
        public DateTime At { get; set; }
        public string Detail { get; set; }
    }
    public sealed class Snapshot
    {
        public List<Employee> Employees { get; } = new List<Employee>();
        public List<Campaign> Campaigns { get; } = new List<Campaign>();
        public List<Claim> Claims { get; } = new List<Claim>();
        public List<Movement> History { get; } = new List<Movement>();
    }
}
