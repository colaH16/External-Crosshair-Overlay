using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace External_Crosshair_Overlay
{
    public partial class App : Application
    {
        SingleInstance instance;

        protected override void OnStartup(StartupEventArgs e)
        {
            bool automatic = e.Args.Contains(SingleInstance.LoginArgument, StringComparer.OrdinalIgnoreCase);
            try
            {
                instance = SingleInstance.Start("ExternalCrosshairOverlay", automatic, 4000);
            }
            catch (Exception)
            {
                if (!automatic)
                    MessageBox.Show("기존 창을 열 수 없습니다. 트레이 아이콘이나 작업 표시줄을 확인하고 잠시 후 다시 시도하세요.",
                        "External Crosshair Overlay", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown(1);
                return;
            }
            if (instance == null) { Shutdown(); return; }

            base.OnStartup(e);
            var window = new ECO_MainGUI();
            MainWindow = window;
            // OnLoad queues the optional initial tray hide at Normal priority.
            // Run any pending request afterwards, including during a slow start.
            window.Loaded += ListenOnce;
            window.Show();
        }

        void ListenOnce(object sender, RoutedEventArgs e)
        {
            var window = (ECO_MainGUI)sender;
            window.Loaded -= ListenOnce;
            instance.Listen(action => Dispatcher.BeginInvoke(DispatcherPriority.Background, action),
                window.RestoreExisting);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            instance?.Dispose();
            base.OnExit(e);
        }
    }
}
