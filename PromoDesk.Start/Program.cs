using System;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PromoDesk.BLL;
using PromoDesk.DAL;
using PromoDesk.Wpf.Reports;
using PromoDesk.Wpf.ViewModels;
using PromoDesk.Wpf.Views;

namespace PromoDesk.Start
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
            bool capture = args.Length > 0 && args[0] == "--capture";
            if (capture && args.Length != 2) return 2;
            try
            {
                string connection;
                if (capture)
                {
                    connection = Environment.GetEnvironmentVariable("PROMODESK_DEMO_CONNECTION");
                    if (connection != @"Data Source=(localdb)\PromoDeskDemo;Initial Catalog=PromoDeskDemo;Integrated Security=True;Connect Timeout=30;Application Name=PromoDesk Capture")
                        throw new ConfigurationErrorsException("Для снимков используйте Tools\\Capture.ps1 с отдельной учебной базой.");
                    RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                }
                else
                {
                    var settings = ConfigurationManager.ConnectionStrings["PromoDesk"];
                    if (settings == null) throw new ConfigurationErrorsException("Добавьте строку подключения PromoDesk в App.config проекта запуска.");
                    connection = settings.ConnectionString;
                }
                var store = new SqlStore(connection);
                var service = new PromoService(store, () => DateTime.UtcNow.AddHours(3));
                var app = new Application();
                var window = new DeskWindow(service);
                if (!capture) return app.Run(window);
                return DemoCapture.Run(app, window, Path.GetFullPath(args[1]));
            }
            catch (Exception e)
            {
                if (capture) DemoCapture.Log(args[1], e);
                else MessageBox.Show(e.GetBaseException().Message, "Не удалось запустить PromoDesk", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }

    internal static class DemoCapture
    {
        internal static void Log(string folder, Exception error)
        {
            try { File.WriteAllText(Path.Combine(folder, "capture-error.txt"), error.ToString()); }
            catch (Exception) { Console.Error.WriteLine(error); }
        }

        internal static int Run(Application app, DeskWindow window, string folder)
        {
            Directory.CreateDirectory(folder);
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += (sender, e) =>
            {
                e.Handled = true;
                Log(folder, e.Exception);
                app.Shutdown(1);
            };
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.WindowStyle = WindowStyle.None;
            window.ResizeMode = ResizeMode.NoResize;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Left = -4000;
            window.Top = 0;
            window.MinWidth = window.Width = 1440;
            window.MinHeight = window.Height = 900;
            window.Loaded += async (sender, e) =>
            {
                try
                {
                    await Capture(window, folder);
                    app.Shutdown(0);
                }
                catch (Exception failure)
                {
                    Log(folder, failure);
                    app.Shutdown(1);
                }
            };
            return app.Run(window);
        }

        private static async Task Capture(DeskWindow window, string folder)
        {
            var vm = (DeskViewModel)window.DataContext;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var timeout = DateTime.UtcNow.AddSeconds(80);
            while (!vm.Enabled && DateTime.UtcNow < timeout) await Task.Delay(50);
            if (!vm.Enabled || vm.Staff.Count == 0) throw new InvalidOperationException(vm.Message);
            vm.Actor = vm.Staff.First(x => x.IsOwner);
            vm.Selected = vm.Listings.First(x => x.Record.Sku == "TM-450");
            var chosen = vm.Requests.Single(x => x.Record.OrderNo == "TM-1002");
            vm.Day = vm.Selected.Record.Published.Date;
            if (vm.DailyRows.Count == 0 || vm.Log.Count == 0)
                throw new InvalidOperationException("Данные выбранной демонстрации не найдены.");

            var form = vm.Form;
            form.Manager = vm.Managers.First(x => x.Id == vm.Selected.Record.ManagerId);
            form.Seller = vm.Selected.Record.Seller;
            form.Sku = vm.Selected.Record.Sku;
            form.Product = vm.Selected.Record.Product;
            form.Post = "Демо-канал / 103";
            form.Price = "2000";
            form.Rate = "50";
            form.Slots = "5";
            form.Budget = "5000";
            form.Fee = "1200";

            var content = (Panel)window.Content;
            content.Background = window.Background;
            content.Width = 1440;
            content.Height = 900;
            for (int i = 0; i < 4; i++)
            {
                vm.Tab = i;
                await Settle(window);
                var tabs = Find<TabControl>(content);
                if (tabs == null || tabs.SelectedIndex != i)
                    throw new InvalidOperationException("Вкладка " + (i + 1) + " недоступна.");
                if (i == 0)
                {
                    var table = Find<DataGrid>(content);
                    if (table == null) throw new InvalidOperationException("Не найдена таблица заявок.");
                    table.SetCurrentValue(DataGrid.SelectedItemProperty, chosen);
                    table.ScrollIntoView(chosen);
                    await Settle(window);
                    var heading = window.FindName("OrderHeader") as TextBlock;
                    if (vm.Request != chosen || heading == null || heading.Text != chosen.Record.OrderNo)
                        throw new InvalidOperationException("Не выбран заказ TM-1002.");
                }
                if (i == 1)
                {
                    if ((window.FindName("PlanPost") as TextBox)?.Text != form.Post
                        || (window.FindName("PlanSlots") as TextBox)?.Text != form.Slots
                        || (window.FindName("PlanBudget") as TextBox)?.Text != form.Budget)
                        throw new InvalidOperationException("Данные формы не соответствуют плану расходов.");
                }
                Save(content, Path.Combine(folder, (i + 1).ToString("00") + ".png"));
            }
            ExcelExport.Save(Path.Combine(folder, "Daily.xlsx"), vm.Day.Value, vm.DailyRows);
        }

        private static async Task Settle(Window window)
        {
            CommandManager.InvalidateRequerySuggested();
            window.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }

        private static T Find<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent is T match) return match;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var result = Find<T>(VisualTreeHelper.GetChild(parent, i));
                if (result != null) return result;
            }
            return null;
        }

        private static void Save(FrameworkElement content, string path)
        {
            var size = new Size(1440, 900);
            content.Measure(size);
            content.Arrange(new Rect(new Point(0, 0), size));
            content.UpdateLayout();
            const int scale = 2;
            int width = (int)Math.Ceiling(content.ActualWidth * scale);
            int height = (int)Math.Ceiling(content.ActualHeight * scale);
            if (width < 1 || height < 1) throw new InvalidOperationException("Пустое окно.");
            var image = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(path)) encoder.Save(file);
        }
    }
}
