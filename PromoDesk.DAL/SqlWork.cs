using System;
using System.Data;
using System.Data.SqlClient;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.DAL
{
    internal sealed class SqlWork : IWork
    {
        private readonly SqlConnection connection;
        private readonly SqlTransaction transaction;

        public Snapshot Data { get; }

        public SqlWork(SqlConnection connection, SqlTransaction transaction, Snapshot data)
        {
            this.connection = connection;
            this.transaction = transaction;
            Data = data;
        }

        public void AddCampaign(Campaign campaign)
        {
            const string sql = @"
DECLARE @sellerId int = (SELECT Id FROM dbo.Sellers WHERE Name = @seller);
IF @sellerId IS NULL
BEGIN
    INSERT dbo.Sellers(Name) VALUES (@seller);
    SET @sellerId = CONVERT(int, SCOPE_IDENTITY());
END;
DECLARE @productId int = (SELECT Id FROM dbo.Products WHERE SellerId = @sellerId AND Sku = @sku);
IF @productId IS NULL
BEGIN
    INSERT dbo.Products(SellerId, Sku, Title) VALUES (@sellerId, @sku, @product);
    SET @productId = CONVERT(int, SCOPE_IDENTITY());
END;
IF EXISTS (SELECT 1 FROM dbo.Products WHERE Id = @productId AND Title <> @product)
    SELECT CONVERT(int, -1);
ELSE
    INSERT dbo.Campaigns(ProductId, ManagerId, Post, Published, Price, Rate, Budget, Fee, Slots)
    OUTPUT inserted.Id
    VALUES (@productId, @managerId, @post, @published, @price, @rate, @budget, @fee, @slots);";
            using (var cmd = Command(sql))
            {
                Add(cmd, "@seller", campaign.Seller);
                Add(cmd, "@product", campaign.Product);
                Add(cmd, "@sku", campaign.Sku);
                Add(cmd, "@managerId", campaign.ManagerId);
                Add(cmd, "@post", campaign.Post);
                Add(cmd, "@published", campaign.Published);
                Add(cmd, "@price", campaign.Price);
                Add(cmd, "@rate", campaign.Rate);
                Add(cmd, "@budget", campaign.Budget);
                Add(cmd, "@fee", campaign.Fee);
                Add(cmd, "@slots", campaign.Slots);
                int id = (int)cmd.ExecuteScalar();
                if (id < 1)
                    throw new InvalidOperationException("У продавца уже есть этот артикул с другим названием товара.");
                campaign.Id = id;
            }
        }

        public void AddClaim(Claim claim)
        {
            const string sql = @"
DECLARE @buyerId int = (SELECT Id FROM dbo.Buyers WHERE Alias = @buyer);
IF @buyerId IS NULL
BEGIN
    INSERT dbo.Buyers(Alias) VALUES (@buyer);
    SET @buyerId = CONVERT(int, SCOPE_IDENTITY());
END;
INSERT dbo.Claims (CampaignId, BuyerId, OrderNo, PaidPrice, Amount, State, Created)
OUTPUT inserted.Id
VALUES (@campaignId, @buyerId, @orderNo, @paidPrice, @amount, @state, @created);";
            using (var cmd = Command(sql))
            {
                Add(cmd, "@buyer", claim.Buyer);
                Add(cmd, "@campaignId", claim.CampaignId);
                Add(cmd, "@orderNo", claim.OrderNo);
                Add(cmd, "@paidPrice", claim.PaidPrice);
                Add(cmd, "@amount", claim.Amount);
                Add(cmd, "@state", (int)claim.State);
                Add(cmd, "@created", claim.Created);
                claim.Id = (int)cmd.ExecuteScalar();
            }
        }

        public void UpdateClaim(Claim claim, Step previous)
        {
            const string sql = @"
UPDATE dbo.Claims
SET State = @state, PurchaseProof = @purchase, ReviewProof = @review,
    Stars = @stars, Receipt = @receipt, Reason = @reason
WHERE Id = @id AND State = @previous;";
            using (var cmd = Command(sql))
            {
                Add(cmd, "@id", claim.Id);
                Add(cmd, "@previous", (int)previous);
                Add(cmd, "@state", (int)claim.State);
                Add(cmd, "@purchase", claim.PurchaseProof);
                Add(cmd, "@review", claim.ReviewProof);
                Add(cmd, "@stars", claim.Stars);
                Add(cmd, "@receipt", claim.Receipt);
                Add(cmd, "@reason", claim.Reason);
                if (cmd.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("Статус заявки изменился. Обновите список.");
            }
        }

        public void AddMovement(Movement movement)
        {
            const string sql = @"
INSERT dbo.Movements (ClaimId, EmployeeId, State, Occurred, Detail)
VALUES (@claimId, @employeeId, @state, @at, @detail);";
            using (var cmd = Command(sql))
            {
                Add(cmd, "@claimId", movement.ClaimId);
                Add(cmd, "@employeeId", movement.EmployeeId);
                Add(cmd, "@state", (int)movement.State);
                Add(cmd, "@at", movement.At);
                Add(cmd, "@detail", movement.Detail);
                cmd.ExecuteNonQuery();
            }
        }

        private SqlCommand Command(string query)
        {
            return new SqlCommand(query, connection, transaction);
        }

        private static void Add(SqlCommand cmd, string name, string value)
        {
            cmd.Parameters.Add(name, SqlDbType.NVarChar, -1).Value =
                string.IsNullOrWhiteSpace(value) ? (object)DBNull.Value : value;
        }

        private static void Add(SqlCommand cmd, string name, int value)
        {
            cmd.Parameters.Add(name, SqlDbType.Int).Value = value;
        }

        private static void Add(SqlCommand cmd, string name, int? value)
        {
            cmd.Parameters.Add(name, SqlDbType.Int).Value = (object)value ?? DBNull.Value;
        }

        private static void Add(SqlCommand cmd, string name, DateTime value)
        {
            cmd.Parameters.Add(name, SqlDbType.DateTime2).Value = value;
        }

        private static void Add(SqlCommand cmd, string name, decimal value)
        {
            var p = cmd.Parameters.Add(name, SqlDbType.Decimal);
            p.Precision = 18;
            p.Scale = 2;
            p.Value = value;
        }
    }
}
