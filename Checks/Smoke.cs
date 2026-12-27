using System;
using System.Linq;
using PromoDesk.BLL;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

internal static class Smoke
{
    private const int Owner = 1, Manager = 2, Other = 3;
    private static int passed, serial;

    private sealed class Memory : IStore, IWork
    {
        public Snapshot Data { get; } = new Snapshot();
        public Snapshot Read() { return Data; }
        public void Write(Action<IWork> change) { change(this); }
        public void AddCampaign(Campaign item)
        {
            item.Id = Data.Campaigns.Count + 1;
            Data.Campaigns.Add(item);
        }
        public void AddClaim(Claim item)
        {
            item.Id = Data.Claims.Count + 1;
            Data.Claims.Add(item);
        }
        public void UpdateClaim(Claim item, Step previous)
        {
            Data.Claims[Data.Claims.FindIndex(x => x.Id == item.Id)] = item;
        }
        public void AddMovement(Movement item) { Data.History.Add(item); }
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception("Ошибка проверки: " + label);
        Console.WriteLine("OK " + (++passed) + ". " + label);
    }

    private static void Reject(Action action, string label)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException ||
                                   ex is UnauthorizedAccessException)
        {
            Check(true, label);
            return;
        }
        throw new Exception("Операция ошибочно разрешена: " + label);
    }

    private static string Detail() { return "https://example.org/proof/" + (++serial); }

    public static int Main()
    {
        try
        {
            Run();
            Console.WriteLine("Проверок пройдено: " + passed);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void Run()
    {
        var store = new Memory();
        store.Data.Employees.Add(new Employee { Id = Owner, Name = "Ирина", IsOwner = true });
        store.Data.Employees.Add(new Employee { Id = Manager, Name = "Анна" });
        store.Data.Employees.Add(new Employee { Id = Other, Name = "Олег" });
        var now = new DateTime(2026, 12, 26, 12, 0, 0);
        var firstDay = now.Date;
        var service = new PromoService(store, () => now);
        service.Publish(Manager, new Campaign
        {
            Seller = "Север", Product = "Термос", Sku = "SKU-111", ManagerId = Manager,
            Post = "https://t.me/promo_test/101", Published = now,
            Price = 2000m, Rate = 50m, Budget = 1500m, Slots = 5, Fee = 200m
        });
        var campaign = service.Load().Campaigns.Single();
        Func<Funds> funds = () => service.Totals(service.Load(), campaign);
        Action<int, Step> move = (id, target) => service.Advance(Manager, id, target, Detail());
        Func<int, Step> state = id => service.Load().Claims.Single(x => x.Id == id).State;
        Reject(() => service.Register(Other, campaign.Id, "Борис", "ORD-100", 1800m), "Чужая кампания");
        service.Register(Manager, campaign.Id, "Антон", "ORD-101", 1800m);
        var order = service.Load().Claims.Single();
        Check(order.Amount == 900m && funds().Reserved == 900m && funds().Available == 600m,
            "Резерв по фактической цене покупки");
        Reject(() => service.Register(Manager, campaign.Id, "Илья", "ORD-101", 1000m), "Дубликат заказа");
        Reject(() => service.Register(Manager, campaign.Id, "Илья", "ORD-102", 1800m), "Превышение бюджета");
        Reject(() => move(order.Id, Step.Paid), "Выплата до выкупа");
        Reject(() => service.Advance(Manager, order.Id, Step.Reviewed, Detail(), 5), "Отзыв до выкупа");
        Reject(() => service.Advance(Other, order.Id, Step.Purchased, Detail()), "Чужая заявка");
        move(order.Id, Step.Purchased);
        Reject(() => move(order.Id, Step.Paid), "Выкуп без отзыва");
        service.Advance(Manager, order.Id, Step.Reviewed, Detail(), 5);
        Check(state(order.Id) == Step.Ready && funds().Reserved == 900m, "Готовность к выплате");
        now = now.AddDays(1);
        service.Advance(Owner, order.Id, Step.Paid, Detail());
        Reject(() => move(order.Id, Step.Paid), "Повторная выплата");
        Check(state(order.Id) == Step.Paid && funds().Paid == 900m && funds().Reserved == 0m &&
              funds().Available == 600m, "Владелец провёл одну выплату");

        foreach (var target in new[] { Step.Cancelled, Step.Returned, Step.Reviewed })
        {
            string number = "ORD-20" + (int)target;
            service.Register(Manager, campaign.Id, "Клиент " + number, number, 1000m);
            int id = service.Load().Claims.Single(x => x.OrderNo == number).Id;
            Check(funds().Reserved == 500m, "Резерв по заявке " + number);
            if (target != Step.Cancelled) move(id, Step.Purchased);
            if (target == Step.Reviewed) service.Advance(Manager, id, target, Detail(), 4);
            else move(id, target);
            Reject(() => move(id, Step.Paid), "Запрет выплаты из " + target);
            Check(state(id) == target && funds().Reserved == 0m && funds().Available == 600m,
                "Освобождение резерва после " + target);
        }
        var before = service.Daily(service.Load(), firstDay).Single();
        var after = service.Daily(service.Load(), now.Date).Single();
        Check(before.Orders == 1 && before.Purchased == 1 && before.Reviews == 1 &&
            before.Positive == 1 && before.Payouts == 0 && before.Paid == 0m && before.Fee == 200m,
            "Операции первого дня сохранились после выплаты");
        Check(after.Orders == 3 && after.Purchased == 2 && after.Cancelled == 1 && after.Returned == 1 &&
            after.Reviews == 1 && after.Positive == 0 && after.Payouts == 1 && after.Paid == 900m &&
            after.Fee == 0m, "Дневной отчёт учитывает только события второго дня");
    }
}
