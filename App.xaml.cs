using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmogShield_Pakistan
{
    public partial class App : Application
    {
        private readonly ResourceDictionary _palette = new();

        public App()
        {
            InitializeComponent();
            _palette["PrimaryGreen"] = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
            _palette["PrimaryGreenDark"] = new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
            _palette["IconGreen"] = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F));
            _palette["LightGreen"] = new SolidColorBrush(Color.FromRgb(0xDC, 0xFC, 0xE7));
            _palette["MainText"] = new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27));
            _palette["GrayText"] = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            _palette["LightGrayText"] = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
            _palette["BorderGray"] = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB));
            _palette["BgGray"] = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
            _palette["CardWhite"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));

            Resources.MergedDictionaries.Add(_palette);
            DispatcherUnhandledException += App_DispatcherUnhandledException;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Services.WorldClock.Start();
            System.Threading.Tasks.Task.Run(() => Services.DatabaseHelper.Initialize());
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show($"Error: {e.Exception.Message}\n\n{e.Exception.StackTrace}",
                "SmogShield Error", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
