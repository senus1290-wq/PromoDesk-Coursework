using System;
using System.Collections.Generic;
using System.Linq;
using PromoDesk.BLL.Rules;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.BLL
{
    public sealed class PromoService : IPromoService
    {
        private readonly IStore store;
        private readonly Func<DateTime> now;
        public PromoService(IStore store, Func<DateTime> now)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.now = now ?? throw new ArgumentNullException(nameof(now));
        }

        public Snapshot Load() => store.Read();
        public DateTime Today => now().Date;
        public decimal Estimate(decimal price, decimal rate) => Cashback.Calculate(price, rate);
        public Funds Totals(Snapshot data, Campaign campaign) => Cashback.Balance(data, campaign);

        public Projection Plan(Campaign campaign)
        {
            if (campaign == null || campaign.Slots < 1 || campaign.Slots > 100000 ||
                campaign.Fee < 0 || campaign.Fee > 999999999m || campaign.Budget < 0 || campaign.Budget > 999999999m)
                throw new InvalidOperationException("Проверьте бюджет, число мест и плату за размещение.");
            var unit = Estimate(campaign.Price, campaign.Rate);
            var required = unit * campaign.Slots;
            return new Projection { Unit = unit, Required = required,
                Covered = (int)Math.Min((decimal)campaign.Slots, decimal.Floor(campaign.Budget / unit)),
                Shortage = Math.Max(0m, required - campaign.Budget), Total = required + campaign.Fee };
        }

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        private static string Value(string text, int max, string field)
        {
            string s = (text ?? "").Trim();
            Require(s.Length > 0 && s.Length <= max && !s.Any(char.IsControl),
                "Проверьте поле «" + field + "». Допустимо от 1 до " + max + " символов.");
            return s;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static void Authorize(Snapshot data, int actor, Campaign campaign)
        {
            var user = data.Employees.Find(e => e.Id == actor);
            Require(user != null && campaign != null, "Сотрудник или публикация не найдены.");
            Require(user.IsOwner || user.Id == campaign.ManagerId, "Эту публикацию ведёт другой менеджер.");
        }

        public void Publish(int employeeId, Campaign campaign)
        {
            Require(campaign != null, "Укажите параметры публикации.");
            campaign.Seller = Value(campaign.Seller, 100, "Продавец");
            campaign.Product = Value(campaign.Product, 100, "Товар");
            campaign.Sku = Value(campaign.Sku, 60, "Артикул");
            campaign.Post = Value(campaign.Post, 180, "Публикация");
            Require(campaign.Slots > 0 && campaign.Slots <= 100000, "Количество мест должно быть от 1 до 100 000.");
            var one = Estimate(campaign.Price, campaign.Rate);
            Require(campaign.Budget >= one && campaign.Budget <= 999999999m && decimal.Round(campaign.Budget, 2) == campaign.Budget,
                "Бюджет должен покрывать хотя бы одну полную компенсацию и не превышать 999 999 999 ₽.");
            Require(campaign.Fee >= 0 && campaign.Fee <= 999999999m && decimal.Round(campaign.Fee, 2) == campaign.Fee,
                "Укажите корректную цену размещения с точностью до копейки.");
            store.Write(w =>
            {
                Authorize(w.Data, employeeId, campaign);
                Require(w.Data.Employees.Any(e => e.Id == campaign.ManagerId && !e.IsOwner), "Выберите менеджера публикации.");
                Require(!w.Data.Campaigns.Any(c => Same(c.Post, campaign.Post)), "Публикация с таким кодом уже есть.");
                campaign.Published = now();
                w.AddCampaign(campaign);
            });
        }

        public void Register(int employeeId, int campaignId, string buyer, string orderNo, decimal paidPrice)
        {
            buyer = Value(buyer, 80, "Покупатель");
            orderNo = Value(orderNo, 60, "Номер заказа");
            store.Write(w =>
            {
                var campaign = w.Data.Campaigns.Find(c => c.Id == campaignId);
                Authorize(w.Data, employeeId, campaign);
                Require(paidPrice <= campaign.Price, "Фактическая сумма превышает цену в публикации.");
                var amount = Estimate(paidPrice, campaign.Rate);
                Require(!w.Data.Claims.Any(c => Same(c.OrderNo, orderNo)), "Заказ с этим номером уже зарегистрирован.");
                Require(!w.Data.Claims.Any(c => c.CampaignId == campaignId && Same(buyer, c.Buyer)),
                    "Покупатель уже участвовал в этой раздаче.");
                var funds = Totals(w.Data, campaign);
                Require(funds.Used < campaign.Slots, "Свободных мест больше нет.");
                Require(funds.Available >= amount, "Недостаточно свободных средств в бюджете раздачи.");
                var claim = new Claim { CampaignId = campaignId, OrderNo = orderNo, Buyer = buyer,
                    PaidPrice = paidPrice, Amount = amount, Created = now(), State = Step.Ordered };
                w.AddClaim(claim);
                w.AddMovement(new Movement { ClaimId = claim.Id, EmployeeId = employeeId, At = claim.Created,
                    State = Step.Ordered, Detail = "Заказ " + orderNo });
            });
        }

        public void Advance(int employeeId, int claimId, Step target, string detail, int? stars = null)
        {
            detail = Value(detail, 200, "Подтверждение или причина");
            store.Write(w =>
            {
                var data = w.Data;
                var c = data.Claims.Find(q => q.Id == claimId);
                Require(c != null, "Заявка не найдена. Обновите список.");
                var campaign = data.Campaigns.Find(p => p.Id == c.CampaignId);
                Authorize(data, employeeId, campaign);
                var previous = c.State;
                Require(previous != Step.Paid, "Выплата уже зарегистрирована. Повторное списание запрещено.");
                switch (target)
                {
                    case Step.Purchased:
                        Require(previous == Step.Ordered, "Выкуп можно подтвердить только для нового заказа.");
                        Require(!data.Claims.Any(x => Same(x.PurchaseProof, detail)), "Этот чек выкупа уже использован.");
                        c.PurchaseProof = detail;
                        break;
                    case Step.Reviewed:
                        Require(previous == Step.Purchased && !string.IsNullOrWhiteSpace(c.PurchaseProof), "Сначала подтвердите выкуп.");
                        Require(stars >= 1 && stars <= 5, "Укажите оценку от 1 до 5.");
                        Require(!data.Claims.Any(x => Same(x.ReviewProof, detail)), "Этот отзыв уже учтён.");
                        c.ReviewProof = detail;
                        c.Stars = stars;
                        if (stars == 5) target = Step.Ready;
                        break;
                    case Step.Paid:
                        Require(previous == Step.Ready && c.Stars == 5 && !string.IsNullOrWhiteSpace(c.PurchaseProof)
                            && !string.IsNullOrWhiteSpace(c.ReviewProof), "Нужны проверенный выкуп и подтверждённый отзыв на 5 звёзд.");
                        Require(!data.Claims.Any(x => Same(x.Receipt, detail)), "Платёж с таким номером уже зарегистрирован.");
                        Require(Estimate(c.PaidPrice, campaign.Rate) == c.Amount && Totals(data, campaign).Available >= 0,
                            "Сумма резерва расходится с условиями раздачи.");
                        c.Receipt = detail;
                        break;
                    case Step.Cancelled:
                        Require(previous == Step.Ordered, "Отменить можно только заказ до выкупа.");
                        c.Reason = detail;
                        break;
                    case Step.Returned:
                        Require(previous == Step.Purchased || previous == Step.Ready || previous == Step.Reviewed,
                            "Возврат допускается после выкупа до выплаты.");
                        c.Reason = detail;
                        break;
                    default:
                        throw new InvalidOperationException("Недопустимое действие для заявки.");
                }
                c.State = target;
                w.UpdateClaim(c, previous);
                w.AddMovement(new Movement { ClaimId = c.Id, EmployeeId = employeeId, State = c.State,
                    At = now(), Detail = detail });
            });
        }

        public List<DailyRow> Daily(Snapshot data, DateTime day)
        {
            var byClaim = data.Claims.ToDictionary(c => c.Id);
            var events = data.History.Where(m => m.At.Date == day.Date).ToLookup(m => byClaim[m.ClaimId].CampaignId);
            var result = new List<DailyRow>();
            foreach (var c in data.Campaigns.OrderBy(c => c.ManagerId).ThenBy(c => c.Id))
            {
                var rows = events[c.Id].ToList();
                if (rows.Count == 0 && c.Published.Date != day.Date) continue;
                result.Add(new DailyRow
                {
                    Manager = data.Employees.Single(e => e.Id == c.ManagerId).Name,
                    Seller = c.Seller, Sku = c.Sku, Product = c.Product,
                    Orders = rows.Count(m => m.State == Step.Ordered),
                    Purchased = rows.Count(m => m.State == Step.Purchased),
                    Reviews = rows.Count(m => m.State == Step.Reviewed || m.State == Step.Ready),
                    Positive = rows.Count(m => m.State == Step.Ready),
                    Payouts = rows.Count(m => m.State == Step.Paid),
                    Cancelled = rows.Count(m => m.State == Step.Cancelled),
                    Returned = rows.Count(m => m.State == Step.Returned),
                    Paid = rows.Where(m => m.State == Step.Paid).Sum(m => byClaim[m.ClaimId].Amount),
                    Fee = c.Published.Date == day.Date ? c.Fee : 0m
                });
            }
            return result;
        }
    }
}
