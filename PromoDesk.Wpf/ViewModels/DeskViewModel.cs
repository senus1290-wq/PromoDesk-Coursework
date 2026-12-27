using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Input;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.Wpf.ViewModels
{
    public interface IDialogs
    {
        bool Confirm(string message);
        bool SaveReport(DateTime day, IEnumerable<DailyRow> rows);
    }

    public sealed class DeskViewModel : BindingBase
    {
        private readonly IPromoService service;
        private readonly IDialogs dialogs;
        private Snapshot data = new Snapshot();
        private Employee actor;
        private Listing selected;
        private RequestRow request;
        private DateTime? day;
        private bool busy, refreshing;
        private string priceText, message = "Подключение к базе данных…";
        private int tab;
        public string Message { get => message; private set { message = value; Raise(nameof(Message)); } }
        public bool Enabled => !busy;
        public int Tab { get => tab; set { tab = value; Raise(nameof(Tab)); } }
        public List<Employee> Staff => data.Employees;
        public List<Employee> Managers { get; private set; } = new List<Employee>();
        public Employee Actor
        {
            get => actor;
            set
            {
                if (refreshing || value == null || actor == value) return;
                actor = value;
                Tab = 0;
                SetContext(null, null, true);
                Message = Role;
            }
        }
        public string Role => actor == null ? "Нет подключения" : actor.IsOwner ? "Владелец" : "Менеджер";
        public bool IsOwner => actor != null && actor.IsOwner;
        public List<Listing> Listings { get; private set; } = new List<Listing>();
        public Listing Selected
        {
            get => selected;
            set
            {
                if (refreshing || value == selected || value == null) return;
                selected = value;
                ResetOrder();
                Present(null);
            }
        }
        public string CampaignInfo { get; private set; }
        public string[] Tiles { get; private set; } = new string[] { "—", "—", "—", "—" };
        public List<RequestRow> Requests { get; private set; } = new List<RequestRow>();
        public List<LogRow> Log { get; private set; } = new List<LogRow>();
        public RequestRow Request
        {
            get => request;
            set
            {
                if (refreshing || value == request) return;
                request = value;
                Raise(nameof(Request));
                ResetDetails();
            }
        }
        public string Hint
        {
            get
            {
                if (request == null) return "Выберите строку с заказом.";
                switch (request.Record.State)
                {
                    case Step.Ordered: return "Сверьте выкуп с чеком. Введите его номер или причину отмены.";
                    case Step.Purchased: return "Проверьте отзыв. Введите его ссылку или код и выберите оценку. При возврате укажите причину.";
                    case Step.Ready: return "Укажите номер проведённого платежа или причину возврата. Программа только фиксирует выплату.";
                    case Step.Reviewed: return "Оценка ниже 5. Резерв освобождён. Для возврата товара укажите причину.";
                    case Step.Paid: return "Выплата зарегистрирована. Платёж " + request.Record.Receipt;
                    default: return request.Record.Reason;
                }
            }
        }
        public string Detail { get; set; }
        public int[] Marks { get; } = new int[] { 1, 2, 3, 4, 5 };
        public int? Stars { get; set; }
        public string Buyer { get; set; }
        public string OrderNo { get; set; }
        public string PriceText { get => priceText; set { priceText = value; Raise(nameof(ReserveHint)); } }
        public string ReserveHint
        {
            get
            {
                if (selected == null) return "—";
                try { return Money(service.Estimate(Number(priceText), selected.Record.Rate)); }
                catch (InvalidOperationException) { return "—"; }
            }
        }
        public PublicationForm Form { get; private set; }
        public DateTime? Day { get => day; set { day = value; Report(); } }
        public List<DailyRow> DailyRows { get; private set; } = new List<DailyRow>();
        public string Summary { get; private set; }
        public ICommand Publish { get; }
        public ICommand Register { get; }
        public ICommand Purchase { get; }
        public ICommand Review { get; }
        public ICommand Payout { get; }
        public ICommand Cancel { get; }
        public ICommand ReturnItem { get; }
        public ICommand Refresh { get; }
        public ICommand Export { get; }

        public DeskViewModel(IPromoService service, IDialogs dialogs)
        {
            this.service = service;
            this.dialogs = dialogs;
            Form = new PublicationForm(service);
            day = service.Today;
            Refresh = new RelayCommand(async () => await Reload(), () => !busy);
            Publish = new RelayCommand(() => CommitPublication(), () => actor != null && !busy);
            Register = new RelayCommand(() => RegisterClaim(), () => selected != null && !busy);
            Purchase = Transition(Step.Purchased, Step.Ordered);
            Review = Transition(Step.Reviewed, Step.Purchased);
            Payout = Transition(Step.Paid, Step.Ready);
            Cancel = Transition(Step.Cancelled, Step.Ordered);
            ReturnItem = Transition(Step.Returned, Step.Purchased, Step.Ready, Step.Reviewed);
            Export = new RelayCommand(() =>
            {
                try
                {
                    if (dialogs.SaveReport(day.Value, DailyRows)) Message = "Отчёт Excel сохранён.";
                }
                catch (Exception e) { Message = "Не удалось сохранить отчёт. Проверьте путь и закройте файл в Excel. " + e.Message; }
            }, () => IsOwner && day.HasValue && !busy);
        }

        private RelayCommand Transition(Step goal, params Step[] allowed)
        {
            return new RelayCommand(() =>
            {
                var id = request.Record.Id;
                var staffId = actor.Id;
                var text = Detail;
                var rating = Stars;
                if (string.IsNullOrWhiteSpace(text)) { Message = "Введите подтверждение или причину в поле над кнопками."; return; }
                if (goal == Step.Paid && !dialogs.Confirm("Отметить выплату " + Money(request.Record.Amount) +
                    " по заказу " + request.Record.OrderNo + "? Перевод денег выполняется вне программы.")) return;
                if (goal == Step.Reviewed && rating.HasValue && rating < 5 &&
                    !dialogs.Confirm("При оценке ниже 5 компенсация не начисляется. Закрыть заявку и освободить резерв?")) return;
                RunChange(() => service.Advance(staffId, id, goal, text, goal == Step.Reviewed ? rating : null),
                    "Событие добавлено в журнал.", null, id);
            }, () => !busy && request != null && allowed.Contains(request.Record.State));
        }

        private void RegisterClaim()
        {
            try
            {
                int employee = actor.Id, campaign = selected.Record.Id;
                var buyer = Buyer;
                var number = OrderNo;
                var price = Number(PriceText);
                RunChange(() => service.Register(employee, campaign, buyer, number, price),
                    "Заявка добавлена. Сумма зарезервирована.", () => ResetOrder());
            }
            catch (Exception e) { Message = e.Message; }
        }

        private void CommitPublication()
        {
            try
            {
                var c = Form.Read();
                int employee = actor.Id;
                RunChange(() => service.Publish(employee, c), "Публикация зарегистрирована.", () =>
                {
                    Form = new PublicationForm(service) { Manager = Managers.FirstOrDefault() };
                    Raise(nameof(Form)); ResetOrder(); Tab = 0;
                }, null, c);
            }
            catch (Exception e) { Message = e.Message; }
        }

        public Task Reload() => Execute(null, "Данные обновлены.", null, request?.Record.Id, null);

        private async void RunChange(Action change, string success, Action after = null, int? requestId = null, Campaign added = null)
        {
            await Execute(change, success, after, requestId, added);
        }

        private async Task Execute(Action change, string success, Action after, int? requestId, Campaign added)
        {
            if (busy) return;
            busy = true; Raise(nameof(Enabled));
            Message = change == null ? "Загрузка данных…" : "Сохранение…";
            bool committed = false;
            try
            {
                if (change != null) { await Task.Run(change); committed = true; }
                var snapshot = await Task.Run(() => service.Load());
                if (snapshot.Employees.Count == 0) throw new InvalidOperationException("Добавьте сотрудников в базу данных.");
                bool first = actor == null;
                int? actorId = actor?.Id;
                data = snapshot;
                actor = data.Employees.FirstOrDefault(e => e.Id == actorId) ?? data.Employees[0];
                SetContext(added?.Id ?? selected?.Record.Id, requestId, first || actor.Id != actorId);
                after?.Invoke();
                Message = success;
            }
            catch (Exception e)
            {
                Message = (committed ? "Запись сохранена. Обновите данные. " : "") + e.Message;
            }
            finally { busy = false; Raise(nameof(Enabled)); CommandManager.InvalidateRequerySuggested(); }
        }

        private void SetContext(int? publicationId, int? requestId, bool reset)
        {
            refreshing = true;
            try
            {
                Managers = Staff.Where(e => !e.IsOwner && (IsOwner || e.Id == actor.Id)).ToList();
                if (reset) Form = new PublicationForm(service);
                Form.Manager = Managers.FirstOrDefault(e => e.Id == Form.Manager?.Id) ?? Managers.FirstOrDefault();
                Listings = data.Campaigns.Where(c => IsOwner || c.ManagerId == actor.Id).OrderBy(c => c.Id)
                    .Select(c => new Listing { Record = c }).ToList();
                selected = Listings.FirstOrDefault(l => l.Record.Id == publicationId) ?? Listings.FirstOrDefault();
                if (reset || (publicationId.HasValue && selected != null && selected.Record.Id != publicationId)) ResetOrder();
                Raise(nameof(Staff), nameof(Actor), nameof(IsOwner), nameof(Role), nameof(Managers), nameof(Form),
                    nameof(Listings), nameof(Selected));
            }
            finally { refreshing = false; }
            Present(requestId);
            Report();
        }

        private void Present(int? id)
        {
            refreshing = true;
            try
            {
                var c = selected?.Record;
                if (c != null)
                {
                    var f = service.Totals(data, c);
                    Tiles = new[] { (c.Slots - f.Used) + " из " + c.Slots, Money(f.Reserved), Money(f.Paid), Money(f.Available) };
                    CampaignInfo = c.Seller + "    /    " + c.Sku + "    /    " + Money(c.Price) + "    /    " +
                        c.Rate.ToString("0.##") + "%    /    " + Staff.First(e => e.Id == c.ManagerId).Name +
                        "    /    пост " + Money(c.Fee) + "    /    бюджет " + Money(c.Budget);
                }
                else { CampaignInfo = "У сотрудника нет раздач. Зарегистрируйте публикацию."; Tiles = new[] { "—", "—", "—", "—" }; }
                Requests = data.Claims.Where(q => q.CampaignId == c?.Id).OrderByDescending(q => q.Id)
                    .Select(q => new RequestRow { Record = q }).ToList();
                request = Requests.FirstOrDefault(r => r.Record.Id == id) ?? Requests.FirstOrDefault(r => r.Record.State == Step.Ordered) ?? Requests.FirstOrDefault();
                var available = Requests.ToDictionary(r => r.Record.Id, r => r.Record);
                Log = data.History.Where(h => available.ContainsKey(h.ClaimId)).OrderByDescending(h => h.At)
                    .Select(h => new LogRow { Time = h.At, Staff = Staff.First(e => e.Id == h.EmployeeId).Name,
                        Order = available[h.ClaimId].OrderNo, Label = Labels.Stage(h.State), Detail = h.Detail }).ToList();
                Raise(nameof(Requests), nameof(Request), nameof(Tiles), nameof(CampaignInfo), nameof(Log), nameof(Selected), nameof(ReserveHint));
                ResetDetails();
            }
            finally { refreshing = false; }
        }

        private void Report()
        {
            DailyRows = IsOwner && day.HasValue ? service.Daily(data, day.Value) : new List<DailyRow>();
            Summary = DailyRows.Count == 0 ? "За выбранный день событий нет." :
                "Заказов " + DailyRows.Sum(r => r.Orders) + "     Выкупов " + DailyRows.Sum(r => r.Purchased)
                + "     Оценок в 5 звёзд — " + DailyRows.Sum(r => r.Positive)
                + "     Выплаты " + Money(DailyRows.Sum(r => r.Paid)) + "     Размещения " + Money(DailyRows.Sum(r => r.Fee));
            Raise(nameof(Summary), nameof(DailyRows));
        }

        private void ResetOrder()
        {
            Buyer = OrderNo = "";
            PriceText = selected?.Record.Price.ToString("0.##") ?? "";
            Raise(nameof(Buyer), nameof(OrderNo), nameof(PriceText));
        }

        private void ResetDetails()
        {
            Detail = "";
            Stars = null;
            Raise(nameof(Detail), nameof(Stars), nameof(Hint));
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
