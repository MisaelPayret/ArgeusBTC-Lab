using System.IO;
using System.Threading;
using System.Windows;
using ArgeusBTC.Desktop.Services;

namespace ArgeusBTC.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0 &&
            string.Equals(e.Args[0], WorkerHeartbeatClient.WorkerModeArgument, StringComparison.Ordinal))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (e.Args.Length != 2)
            {
                Environment.ExitCode = 2;
                Shutdown();
                return;
            }

            RunHeartbeatWorker(e.Args[1]);
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    private async void RunHeartbeatWorker(string pipeName)
    {
        try
        {
            await WorkerHeartbeatClient.ConnectAndRunAsync(pipeName, CancellationToken.None);
        }
        catch (IOException)
        {
            Environment.ExitCode = 1;
        }
        catch (TimeoutException)
        {
            Environment.ExitCode = 1;
        }
        catch (ArgumentException)
        {
            Environment.ExitCode = 1;
        }
        finally
        {
            Shutdown();
        }
    }
}
