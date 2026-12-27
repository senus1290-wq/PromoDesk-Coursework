using System;
using System.Data.SqlClient;
using PromoDesk.Domain;

namespace PromoDesk.DAL
{
    internal static class SnapshotReader
    {
        private const string Query = @"
SELECT Id, Name, IsOwner FROM dbo.Employees ORDER BY Id;
SELECT c.Id, c.ManagerId, s.Name, p.Title, p.Sku, c.Post, c.Published,
       c.Price, c.Rate, c.Budget, c.Fee, c.Slots
FROM dbo.Campaigns c
JOIN dbo.Products p ON p.Id = c.ProductId
JOIN dbo.Sellers s ON s.Id = p.SellerId
ORDER BY c.Id;
SELECT c.Id, c.CampaignId, b.Alias, c.OrderNo, c.PaidPrice, c.Amount, c.State,
       c.Created, c.PurchaseProof, c.ReviewProof, c.Stars, c.Receipt, c.Reason
FROM dbo.Claims c JOIN dbo.Buyers b ON b.Id = c.BuyerId
ORDER BY c.Id;
SELECT ClaimId, EmployeeId, State, Occurred, Detail
FROM dbo.Movements ORDER BY Occurred, Id;";

        public static Snapshot Load(SqlConnection connection, SqlTransaction transaction)
        {
            var data = new Snapshot();
            using (var cmd = new SqlCommand(Query, connection, transaction))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                    data.Employees.Add(new Employee
                    {
                        Id = r.GetInt32(0), Name = r.GetString(1), IsOwner = r.GetBoolean(2)
                    });

                r.NextResult();
                while (r.Read())
                    data.Campaigns.Add(new Campaign
                    {
                        Id = r.GetInt32(0), ManagerId = r.GetInt32(1), Seller = r.GetString(2),
                        Product = r.GetString(3), Sku = r.GetString(4), Post = r.GetString(5),
                        Published = r.GetDateTime(6), Price = r.GetDecimal(7), Rate = r.GetDecimal(8),
                        Budget = r.GetDecimal(9), Fee = r.GetDecimal(10), Slots = r.GetInt32(11)
                    });

                r.NextResult();
                while (r.Read())
                    data.Claims.Add(new Claim
                    {
                        Id = r.GetInt32(0), CampaignId = r.GetInt32(1), Buyer = r.GetString(2),
                        OrderNo = r.GetString(3), PaidPrice = r.GetDecimal(4), Amount = r.GetDecimal(5),
                        State = (Step)r.GetInt32(6), Created = r.GetDateTime(7), PurchaseProof = Text(r, 8),
                        ReviewProof = Text(r, 9), Stars = r.IsDBNull(10) ? (int?)null : r.GetInt32(10),
                        Receipt = Text(r, 11), Reason = Text(r, 12)
                    });

                r.NextResult();
                while (r.Read())
                    data.History.Add(new Movement
                    {
                        ClaimId = r.GetInt32(0), EmployeeId = r.GetInt32(1), State = (Step)r.GetInt32(2),
                        At = r.GetDateTime(3), Detail = r.GetString(4)
                    });
            }
            return data;
        }

        private static string Text(SqlDataReader reader, int index)
        {
            return reader.IsDBNull(index) ? null : reader.GetString(index);
        }
    }
}
