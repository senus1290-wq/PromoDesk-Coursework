using System;
using System.Linq;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.BLL.Rules
{
    internal static class Cashback
    {
        public static decimal Calculate(decimal price, decimal rate)
        {
            if (price <= 0 || price > 999999999m || decimal.Round(price, 2) != price)
                throw new InvalidOperationException("Укажите цену в рублях с точностью до копейки.");
            if (rate <= 0 || rate > 100 || decimal.Round(rate, 2) != rate)
                throw new InvalidOperationException("Процент должен быть от 0,01 до 100 с точностью до сотых.");
            var value = decimal.Round(price * rate / 100m, 2, MidpointRounding.AwayFromZero);
            if (value <= 0) throw new InvalidOperationException("Сумма компенсации меньше одной копейки.");
            return value;
        }

        public static bool Reserves(Step state)
        {
            return state == Step.Ordered || state == Step.Purchased || state == Step.Ready;
        }

        public static Funds Balance(Snapshot data, Campaign campaign)
        {
            var claims = data.Claims.Where(c => c.CampaignId == campaign.Id).ToList();
            var reserved = claims.Where(c => Reserves(c.State)).Sum(c => c.Amount);
            var paid = claims.Where(c => c.State == Step.Paid).Sum(c => c.Amount);
            return new Funds
            {
                Used = claims.Count(c => Reserves(c.State) || c.State == Step.Paid),
                Reserved = reserved,
                Paid = paid,
                Available = campaign.Budget - reserved - paid
            };
        }
    }
}
