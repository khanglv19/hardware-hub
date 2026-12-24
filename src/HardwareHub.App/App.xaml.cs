using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Xaml;
using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using HardwareHub.Application;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Settings;
using HardwareHub.Contracts;
using HardwareHub.Infrastructure;
using HardwareHub.Infrastructure.Persistence;
using Serilog;

namespace HardwareHub.App;

/// <summary>
/// Composition root: nơi duy nhất ghép các lớp lại với nhau (Generic Host + DI + Serilog).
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
                // Bán hàng, trả hàng, thu nợ, kết toán, đăng nhập đều đi qua máy chủ HardwareHub (dịch vụ Windows trên máy này)
                var api = ctx.Configuration["Api:BaseUrl"] ?? throw new InvalidOperationException("Thiếu 'Api:BaseUrl' trong appsettings.json.");
                services.AddSingleton(new HardwareHubClient(new HttpClient { BaseAddress = new Uri(api), Timeout = TimeSpan.FromSeconds(30) }));
                services.AddSingleton(new StoreOptions());
                services.AddSingleton(ctx.Configuration.GetSection(PrintingOptions.Section).Get<PrintingOptions>() ?? new PrintingOptions());
                services.AddSingleton<SettingsService>();
                services.AddSingleton<PrintService>();
                services.AddSingleton<IDialogService, DialogService>();

                services.AddApplication();
                services.AddInfrastructure(ctx.Configuration.GetConnectionString("HardwareHub")
                                           ?? throw new InvalidOperationException("Thiếu chuỗi kết nối 'HardwareHub' trong appsettings.json."));

                services.AddSingleton<UserSession>();
                services.AddSingleton<ICurrentUser>(sp => sp.GetRequiredService<UserSession>());
                services.AddSingleton<IUseCases, ScopedUseCases>();
                services.AddSingleton<INavigationService, NavigationService>();

                services.AddTransient<LoginViewModel>();
                services.AddSingleton<PosViewModel>();
                services.AddTransient<CustomersViewModel>();
                services.AddTransient<SuppliersViewModel>();
                services.AddTransient<PromotionsViewModel>();
                services.AddTransient<PriceLookupViewModel>();
                services.AddSingleton<PurchasingViewModel>();
                services.AddTransient<DebtsViewModel>();
                services.AddTransient<InvoicesViewModel>();
                services.AddTransient<ReportsViewModel>();
                services.AddSingleton<ReturnsViewModel>();
                services.AddSingleton<StockCountViewModel>();
                services.AddTransient<SettingsViewModel>();
                services.AddSingleton<DataExchangeViewModel>();
                services.AddSingleton<FileService>();
                services.AddTransient<ProductsViewModel>();
                services.AddTransient<BulkPriceViewModel>();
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

        try
        {
            await using var scope = Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            await SettingsService.ImportOldSettingsAsync(scope.ServiceProvider.GetRequiredService<IStoreSettings>(), Services.GetRequiredService<IConfiguration>());
#if DEBUG
            if (Environment.GetCommandLineArgs().Contains("--smoke")) { await SmokeTestAsync(); return; }
#endif
            ((MainWindow)_window).ShowLogin();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Không kết nối được cơ sở dữ liệu");
            ((MainWindow)_window).ShowFatal("Không kết nối được SQL Server. Kiểm tra dịch vụ SQL Server và chuỗi kết nối trong appsettings.json.\n\n" + ex.Message);
        }
    }
}
