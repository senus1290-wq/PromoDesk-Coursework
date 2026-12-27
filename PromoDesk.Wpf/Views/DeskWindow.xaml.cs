using System;
using System.Collections.Generic;
using System.Windows;
using Microsoft.Win32;
using PromoDesk.Wpf.ViewModels;
using PromoDesk.Wpf.Reports;
using PromoDesk.Interfaces;

namespace PromoDesk.Wpf.Views
{
    public partial class DeskWindow : Window, IDialogs
    {
        public DeskWindow(IPromoService service)
        {
            InitializeComponent();
            var model = new DeskViewModel(service, this);
            DataContext = model;
            Loaded += async (s, e) => await model.Reload();
        }
        public bool Confirm(string message)
        {
            return MessageBox.Show(this, message, "Подтверждение", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        public bool SaveReport(DateTime day, IEnumerable<DailyRow> rows)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Отчёт владельца", FileName = "PromoDesk_" + day.ToString("yyyy-MM-dd") + ".xlsx",
                Filter = "Книга Excel (*.xlsx)|*.xlsx", DefaultExt = ".xlsx", AddExtension = true, OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true) return false;
            ExcelExport.Save(dialog.FileName, day, rows);
            return true;
        }
    }
}
