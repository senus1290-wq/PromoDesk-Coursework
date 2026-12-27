using System;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.Wpf.ViewModels
{
    public sealed class PublicationForm : BindingBase
    {
        private readonly IPromoService service;
        public PublicationForm(IPromoService service) { this.service = service; }
        public string Product { get; set; }
        public string Seller { get; set; }
        public string Sku { get; set; }
        public string Post { get; set; }
        private Employee manager;
        public Employee Manager
        {
            get => manager;
            set
            {
                if (value == null || manager == value) return;
                manager = value;
                Raise(nameof(Manager));
            }
        }
        private string price = "2000", rate = "50", slots = "10", budget = "10000", fee = "1200";
        public string Price { get => price; set { price = value; Raise(nameof(Forecast)); } }
        public string Rate { get => rate; set { rate = value; Raise(nameof(Forecast)); } }
        public string Slots { get => slots; set { slots = value; Raise(nameof(Forecast)); } }
        public string Budget { get => budget; set { budget = value; Raise(nameof(Forecast)); } }
        public string Fee { get => fee; set { fee = value; Raise(nameof(Forecast)); } }
        public Campaign Read()
        {
            int n;
            if (!int.TryParse(Slots, out n) || n < 1 || n > 100000)
                throw new InvalidOperationException("Укажите от 1 до 100 000 мест.");
            return new Campaign { Seller = Seller, Product = Product, Sku = Sku, Post = Post, ManagerId = Manager?.Id ?? 0,
                Price = Number(Price), Rate = Number(Rate), Slots = n, Budget = Number(Budget), Fee = Number(Fee) };
        }
        public string Forecast
        {
            get
            {
                try
                {
                    var c = Read();
                    var estimate = service.Plan(c);
                    return "За один выкуп при полной цене     " + Money(estimate.Unit)
                        + "\nБюджет на все места     " + Money(estimate.Required)
                        + "\nОбеспечено мест     " + estimate.Covered + " из " + c.Slots
                        + "\nДефицит бюджета     " + Money(estimate.Shortage)
                        + "\nПолная стоимость с постом     " + Money(estimate.Total);
                }
                catch (InvalidOperationException e) { return e.Message; }
            }
        }
    }
}
