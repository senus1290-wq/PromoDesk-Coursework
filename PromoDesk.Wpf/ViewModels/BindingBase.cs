using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;

namespace PromoDesk.Wpf.ViewModels
{
    public abstract class BindingBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise(params string[] properties)
        {
            foreach (var name in properties)
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        protected static decimal Number(string text)
        {
            decimal amount;
            var normalized = (text ?? "").Trim().Replace(',', '.');
            if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
                throw new InvalidOperationException("Укажите сумму цифрами, например 1450,50.");
            return amount;
        }
        protected static string Money(decimal amount) => amount.ToString("N2", CultureInfo.GetCultureInfo("ru-RU")) + " ₽";
    }

    public sealed class RelayCommand : ICommand
    {
        private readonly Action action;
        private readonly Func<bool> enabled;
        public RelayCommand(Action action, Func<bool> enabled = null)
        {
            this.action = action;
            this.enabled = enabled;
        }
        public event EventHandler CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }
        public bool CanExecute(object parameter) => enabled == null || enabled();
        public void Execute(object parameter) { if (CanExecute(parameter)) action(); }
    }
}
