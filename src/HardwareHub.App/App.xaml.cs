using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Xaml;
using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;
using HardwareHub.Printing;
using Serilog;

namespace HardwareHub.App;

/// <summary>
/// Composition root: nơi duy nhất ghép các phần của app lại với nhau (Generic Host + DI + Serilog).
/// </summary>
public partial class App : Microsoft.UI.Xaml.Application
{
    private readonly IHost _host;
    private Window? _window;

    public static IServiceProvider Services => ((App)Current)._host.Services;

    public XamlRoot? MainXamlRoot => _window?.Content?.XamlRoot;
    public Window? MainWindow => _window;

    public App()
    {
        InitializeComponent();

        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardwareHub", "logs");

        _host = Host.CreateDefaultBuilder()
            .UseContentRoot(AppContext.BaseDirectory)
            .ConfigureAppConfiguration(cfg => cfg.AddJsonFile(SettingsService.FilePath, optional: true, reloadOnChange: false))
            .UseSerilog((ctx, cfg) =>
            {
                cfg.ReadFrom.Configuration(ctx.Configuration)
                    .Enrich.FromLogContext()
                    .Enrich.WithProperty("Application", "HardwareHub")
                    .Enrich.WithProperty("MachineName", Environment.MachineName)
                    .WriteTo.File(Path.Combine(logDir, "hardwarehub-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 60);

                // Gửi log sang hệ thống log tập trung LogHub khi đã cấu hình API key (mục "LogHub" trong appsettings.json).
                // Sink gửi nền theo lô: LogHub tắt hay mất mạng thì app vẫn chạy bình thường, log vẫn có trong file.
                var logHub = ctx.Configuration.GetSection(LogHubOptions.Section).Get<LogHubOptions>() ?? new LogHubOptions();
                if (logHub.IsConfigured)
                    cfg.WriteTo.LogHub(logHub.ServerUrl!, logHub.ApiKey!, restrictedToMinimumLevel: logHub.MinimumLevel);
            })
            .ConfigureServices((ctx, services) =>
            {
                // Mọi dữ liệu đều đi qua máy chủ HardwareHub (dịch vụ Windows trên máy này); app không nối tới SQL Server
                var api = ctx.Configuration["Api:BaseUrl"] ?? throw new InvalidOperationException("Thiếu 'Api:BaseUrl' trong appsettings.json.");
                services.AddSingleton(new HardwareHubClient(new HttpClient { BaseAddress = new Uri(api), Timeout = TimeSpan.FromSeconds(30) }));
                services.AddSingleton(new StoreOptions());
                services.AddSingleton(ctx.Configuration.GetSection(PrintingOptions.Section).Get<PrintingOptions>() ?? new PrintingOptions());
                services.AddSingleton<SettingsService>();
                services.AddSingleton<PrintService>();
                services.AddSingleton<IDialogService, DialogService>();

                services.AddSingleton<IDocumentRenderer, DocumentRenderer>();

                services.AddSingleton<UserSession>();
                services.AddSingleton<INavigationService, NavigationService>();

                services.AddSingleton<StatusBarViewModel>();
                services.AddTransient<LoginViewModel>();
                services.AddSingleton<PosViewModel>();
                services.AddTransient<LookupViewModel>();
                services.AddTransient<DebtsViewModel>();
                services.AddSingleton<ReturnsViewModel>();
                services.AddTransient<SettingsViewModel>();
                services.AddTransient<CloseOutViewModel>();
            })
            .Build();

        UnhandledException += (_, e) => Log.Fatal(e.Exception, "Lỗi chưa xử lý trên giao diện");
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        await _host.StartAsync();
        Log.Information("HardwareHub khởi động");

        _window = new MainWindow();
        _window.Activate();

#if DEBUG
        if (Environment.GetCommandLineArgs().Contains("--smoke")) { await SmokeTestAsync(); return; }
#endif
        ((MainWindow)_window).ShowLogin();
    }
}
