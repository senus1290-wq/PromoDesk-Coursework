using System;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.Wpf.ViewModels
{
    public sealed class PublicationForm : BindingBase
    {
        private readonly IPromoService service;
        public PublicationForm(IPromoService service) { this.service = service; }
        private string product;
        public string Product { get => product; set { product = value; Raise(nameof(Product)); } }
        private string seller;
        public string Seller { get => seller; set { seller = value; Raise(nameof(Seller)); } }
        private string sku;
        public string Sku { get => sku; set { sku = value; Raise(nameof(Sku)); } }
        private string post;
        public string Post { get => post; set { post = value; Raise(nameof(Post)); } }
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
        public string Price { get => price; set { price = value; Raise(nameof(Price), nameof(Forecast)); } }
        public string Rate { get => rate; set { rate = value; Raise(nameof(Rate), nameof(Forecast)); } }
        public string Slots { get => slots; set { slots = value; Raise(nameof(Slots), nameof(Forecast)); } }
        public string Budget { get => budget; set { budget = value; Raise(nameof(Budget), nameof(Forecast)); } }
        public string Fee { get => fee; set { fee = value; Raise(nameof(Fee), nameof(Forecast)); } }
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
