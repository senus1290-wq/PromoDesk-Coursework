using System;
using PromoDesk.Domain;

namespace PromoDesk.Wpf.ViewModels
{
    public static class Labels
    {
        public static string Stage(Step stage)
        {
            switch (stage)
            {
                case Step.Ordered: return "Ждём выкупа";
                case Step.Purchased: return "Ждём отзыва";
                case Step.Ready: return "К выплате";
                case Step.Paid: return "Выплачено";
                case Step.Reviewed: return "Без выплаты";
                case Step.Cancelled: return "Отмена";
                case Step.Returned: return "Возврат";
                default: return "—";
            }
        }
    }
    public sealed class RequestRow
    {
        public Claim Record { get; set; }
        public string Label => Labels.Stage(Record.State);
    }
    public sealed class LogRow
    {
        public DateTime Time { get; set; }
        public string Staff { get; set; }
        public string Order { get; set; }
        public string Label { get; set; }
        public string Detail { get; set; }
    }
    public sealed class Listing
    {
        public Campaign Record { get; set; }
        public string Name => Record.Product + "   /   " + Record.Post;
    }
}
