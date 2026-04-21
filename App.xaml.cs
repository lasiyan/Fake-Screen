using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace FakeScreen;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
	private const string SingleInstanceMutexName = @"Local\FakeScreen.SingleInstance.Mutex";
	private const string ActivateSignalName = @"Local\FakeScreen.SingleInstance.Activate";

	private Mutex? _singleInstanceMutex;
	private EventWaitHandle? _activateSignal;
	private RegisteredWaitHandle? _activateSignalRegistration;

	protected override void OnStartup(StartupEventArgs e)
	{
		_singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance);
		if (!isFirstInstance)
		{
			SignalExistingInstance();
			Shutdown();
			return;
		}

		_activateSignal = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, ActivateSignalName);
		_activateSignalRegistration = ThreadPool.RegisterWaitForSingleObject(
			_activateSignal,
			(_, _) =>
			{
				Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(ActivateMainWindow));
			},
			state: null,
			millisecondsTimeOutInterval: Timeout.Infinite,
			executeOnlyOnce: false);

		var mainWindow = new MainWindow();
		MainWindow = mainWindow;
		mainWindow.Show();

		base.OnStartup(e);
	}

	protected override void OnExit(ExitEventArgs e)
	{
		_activateSignalRegistration?.Unregister(null);
		_activateSignal?.Dispose();
		_singleInstanceMutex?.ReleaseMutex();
		_singleInstanceMutex?.Dispose();

		base.OnExit(e);
	}

	private static void SignalExistingInstance()
	{
		try
		{
			using var signal = EventWaitHandle.OpenExisting(ActivateSignalName);
			signal.Set();
		}
		catch
		{
		}
	}

	private void ActivateMainWindow()
	{
		if (MainWindow is MainWindow mainWindow)
		{
			mainWindow.RestoreMainWindow();
		}
	}
}

