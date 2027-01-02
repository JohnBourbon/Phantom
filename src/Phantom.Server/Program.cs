using System.Security.Cryptography;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Interfaces;
using Phantom.Server.LobbyServer;
using Phantom.Server.Networking;
using Phantom.Server.Services;
using Phantom.Server.Utils;
using Phantom.Server.LobbyServer.Stage;
using log4net.Config;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Phantom.Server;

internal class Program
{
    static async Task Main(string[] args)
    {
        PhoneMemory.RaiseLimit(args);
        if (args.Contains("--headless", StringComparer.Ordinal))
        {
            // Started by Phantom GM Tools with redirected stdout: if GM Tools closes, the pipe
            // breaks and any Console.Write would crash the server. Ignore those write errors.
            Console.SetOut(new SafeConsoleWriter(Console.Out));
            Console.SetError(new SafeConsoleWriter(Console.Error));
        }
        try
        {
            XmlConfigurator.Configure(new FileInfo("log4net.config"));
            // The game data now lives in the database, and JsonDb loads it on first use (before the
            // web host is built), so the database connection has to be configured first.
            ConfigureDatabaseEarly();
            Console.WriteLine($"Phantom Server v{Assembly.GetExecutingAssembly().GetName().Version}");
            Console.WriteLine("Targeting game version " + GameConfig.Root.TargetVersion);
            Console.WriteLine("Git commit " + GitUpdateCheck.GitCommit);
            var gameCommonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamecommon.json");
            if (!File.Exists(gameCommonPath))
            {
                // The game data key is public; create the file so a fresh server starts on its own.
                try
                {
                    File.WriteAllText(gameCommonPath, "{\"SmallNumber\":\"y8Icb/P1B/UFusrUmCiEH/DROMdh39bmZJqFEz4aagxoDivE33L4xlXkexQ2GDun0SCBItGpGIRlEwvtowDl2Q==\"}");
                    Console.WriteLine("gamecommon.json was missing; created it with the default game data key.");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"gamecommon.json does not exist in the server directory and could not be created: {ex.Message}");
                    return;
                }
            }
            
            try
            {
                if (args.Length == 0 || args[0] != "--headless")
                    await GitUpdateCheck.CheckForUpdates();
            }
            catch(Exception ex)
            {
                Console.WriteLine("Failed to check for updates: " + ex.Message);
            }

            await GameData.CreateAsync();
            try
            {
                int imported = GameLocaleImporter.Import();
                if (imported > 0) Console.WriteLine($"Imported {imported} game text tables from the PC client.");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Game text import failed: {ex.Message}");
            }
            foreach (var user in JsonDb.Instance.Users)
            {
                if (user.LastNormalStageCleared >= 6000002)
                {
                    ClearStage.EnsureDefaultCharacters(user);
                }
                ClearStage.ReconcileMainQuests(user, logToConsole: false);
                MessengerMessageCreator.CreateAllEligibleOpeners(user, logToConsole: false);
            }

            Console.WriteLine("Initializing database");
            JsonDb.Save();

            // While there is internet, save what the PC client needs to start without it.
            _ = Task.Run(OfflineResources.PrepareInstalledAsync);
            GameDataUpdate.Start();

            Logging.WriteLine("Register handlers");
            LobbyHandler.Init();

            Logging.WriteLine("Starting ASP.NET core on ports 80 and 443");
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

            // Configure HTTPS
            X509Certificate2 serverCertificate = LoadServerCertificate();
            HttpsConnectionAdapterOptions httpsConnectionAdapterOptions = new()
            {
                SslProtocols = System.Security.Authentication.SslProtocols.Tls12,
                ClientCertificateMode = ClientCertificateMode.AllowCertificate,
                ServerCertificate = serverCertificate
            };

            builder.WebHost.ConfigureKestrel(serverOptions =>
            {
                int httpsPort = builder.Configuration.GetValue<int?>("HttpsPort") ?? 443;
                serverOptions.Listen(IPAddress.Any, httpsPort,
                    listenOptions =>
                    {
                        listenOptions.Protocols = HttpProtocols.Http1AndHttp2AndHttp3;
                        listenOptions.UseHttps(serverCertificate);
                    });
                int httpPort = builder.Configuration.GetValue<int?>("HttpPort") ?? 80;
                serverOptions.Listen(IPAddress.Loopback, httpPort,
               listenOptions =>
               {
                   listenOptions.Protocols = HttpProtocols.Http1;
               });
                // Co-op room server: the game speaks gRPC over cleartext HTTP/2 here.
                serverOptions.Listen(IPAddress.Any, Phantom.Server.LobbyServer.PartyMatch.CoopRoomProbe.Port,
                    listenOptions => listenOptions.Protocols = HttpProtocols.Http2);
                // TODO
                serverOptions.AllowSynchronousIO = true;
            });


            // Add services to the container.
            string connectionString = builder.Configuration.GetConnectionString("PhantomConnection").Replace("(startupDirectory)", AppDomain.CurrentDomain.BaseDirectory);
            string connectionType = builder.Configuration.GetConnectionString("PhantomConnectionType").ToLower();
            GameContext.InitializeOptions(connectionString, connectionType);
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<IUserService, UserService>();
            builder.Services.AddSingleton<MessengerAdminService>();
            builder.Services.AddHostedService<Phantom.Server.LobbyServer.PartyMatch.CoopRoomProbe>();
            builder.Services.AddHostedService<CoopRankingSettlement>();
            builder.Services.AddDbContext<GameContext>(options =>
            {
                switch (connectionType?.ToLowerInvariant())
                {
                    case "sql":
                        options.UseSqlServer(connectionString);
                        break;

                    case "mysql":
                        options.UseMySQL(connectionString);
                        break;

                    case "npgsql":
                        options.UseNpgsql(connectionString);
                        break;

                    default:
                        options.UseSqlite(connectionString);
                        break;
                }
            });
            builder.Services.AddControllers(options =>
            {
                options.AllowEmptyInputInBodyModelBinding = true;
                options.OutputFormatters.Insert(0, new ProtobufOutputFormatter());
            });
            // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddRouting();
            builder.Services.AddHttpClient();

            builder.Logging.ClearProviders();
            builder.Logging.AddColorConsoleLogger(configuration =>
            {
                // Replace warning value from appsettings.json of "Cyan"
                configuration.LogLevelToColorMap[LogLevel.Warning] = ConsoleColor.Yellow;
                // Replace warning value from appsettings.json of "Red"
                configuration.LogLevelToColorMap[LogLevel.Error] = ConsoleColor.DarkRed;
            });


            WebApplication app = builder.Build();
            CreateDbIfNotExists(app);

            // Keep a startup scope alive for legacy code paths that use
            // GameContext.Instance (e.g. User.AddTrigger). GameContext is registered
            // as scoped, so it cannot be resolved directly from the root provider.
            // The scope is disposed automatically after app.Run() returns.
            using IServiceScope gameContextScope = app.Services.CreateScope();
            GameContext.SetInstance(gameContextScope.ServiceProvider.GetRequiredService<GameContext>());

            app.Use(async (ctx, next) =>
            {
                if (ctx.Connection.LocalPort == Phantom.Server.LobbyServer.PartyMatch.CoopRoomProbe.Port)
                    await Phantom.Server.LobbyServer.PartyMatch.CoopRoomProbe.HandleGrpcAsync(ctx);
                else
                    await next();
            });
            app.Use(async (ctx, next) =>
            {
                if (Phantom.Server.LobbyServer.PartyMatch.MatchService.IsMatchPath(ctx.Request.Path))
                    await Phantom.Server.LobbyServer.PartyMatch.MatchService.HandleAsync(ctx);
                else
                    await next();
            });
            app.Use(async (ctx, next) =>
            {
                if (ctx.Request.Path.StartsWithSegments("/v1")) GameDataUpdate.OnActivity();
                await next();
            });
            app.UseMiddleware<EncryptionMiddleware>();


            // app.UseHttpsRedirection();

            app.UseAuthorization();
            app.UseRouting();
            app.MapControllers();

            app.MapGet("/prdenv/{**all}", AssetDownloadUtil.HandleReq);
            app.MapGet("/PC/{**all}", AssetDownloadUtil.HandleReq);
            app.MapGet("/media/{**all}", AssetDownloadUtil.HandleReq);
            app.MapGet("/cash-shop/complete", () => Results.Content(
                """
                <!doctype html>
                <html lang="en">
                <head><meta charset="utf-8"><title>Phantom Cash Shop</title></head>
                <body>
                  <p>Returning to the Cash Shop. Close this window if it stays open.</p>
                  <script>
                    const message = JSON.stringify({ INTLMethod: "closeWebView" });
                    if (window.chrome?.webview) {
                      window.chrome.webview.postMessage(message);
                    } else if (window.tbs_external?.nativeCall) {
                      window.tbs_external.nativeCall("closeWebView", [message]);
                    }
                  </script>
                </body>
                </html>
                """, "text/html; charset=utf-8"));
            app.MapPost("/rqd/sync", HandleRqd);

            // Diagnostic: echo the received request body's length + SHA256 so we can
            // test byte-integrity of large POST bodies through the nginx/frp chain.
            app.MapPost("/echotest", async (HttpContext ctx) =>
            {
                using var ms = new MemoryStream();
                await ctx.Request.Body.CopyToAsync(ms);
                byte[] b = ms.ToArray();
                string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b));
                return $"len={b.Length} sha={sha}";
            });

            // NOTE: pub prefixes shows public (production server), local is local server (does not have any effect), dev is development server, etc.
            // It does not have any effect, except for the publisher server, which adds a watermark?

            app.MapGet("/route/{**all}", (HttpContext ctx) => @"{
          ""Config"": [
            {
              ""VersionRange"": {
                ""From"": ""{GameMinVer}"",
                ""To"": ""{GameMaxVer}"",
                ""PackageName"": ""com.proximabeta.nikke""
              },
              ""Route"": [
                {
                  ""WorldId"": 81,
                  ""Name"": ""pub:live-jp"",
                  ""Url"": ""{ServerUrl}"",
                  ""Description"": ""JAPAN"",
                  ""Tags"": []
                },
                {
                  ""WorldId"": 82,
                  ""Name"": ""pub:live-na"",
                  ""Url"": ""{ServerUrl}"",
                  ""Description"": ""NA"",
                  ""Tags"": []
                },
                {
                  ""WorldId"": 83,
                  ""Name"": ""pub:live-kr"",
                  ""Url"": ""{ServerUrl}"",
                  ""Description"": ""KOREA"",
                  ""Tags"": []
                },
                {
                  ""WorldId"": 84,
                  ""Name"": ""pub:live-global"",
                  ""Url"": ""{ServerUrl}"",
                  ""Description"": ""GLOBAL"",
                  ""Tags"": []
                },
                {
                  ""WorldId"": 85,
                  ""Name"": ""pub:live-sea"",
                  ""Url"": ""{ServerUrl}"",
                  ""Description"": ""SEA"",
                  ""Tags"": []
                }
              ]
            },
            {
              ""VersionRange"": {
                ""From"": ""{GameMinVer}"",
                ""To"": ""{GameMaxVer}"",
                ""PackageName"": ""com.gamamobi.nikke""
              },
              ""Route"": [
                {
                  ""WorldId"": 91,
                  ""Name"": ""pub:live-hmt"",
                  ""Url"": ""{ServerUrl}"",
                  ""Description"": ""HMT"",
                  ""Tags"": []
                }
              ]
            }
          ]
        }".Replace("{GameMinVer}", GameConfig.Root.GameMinVer).Replace("{GameMaxVer}", GameConfig.Root.GameMaxVer).Replace("{ServerUrl}", "https://global-lobby.nikke-kr.com/"));

            // Respond to GET/POST/HEAD on the root so health-check probes from proxies
            // (e.g. AnimeGamesProxy on Android) that POST/HEAD the base URL get a 200
            // instead of a 405 Method Not Allowed.
            app.MapMethods("/", new[] { "GET", "POST", "HEAD" }, () =>
            {
                return $"Phantom Server v{Assembly.GetExecutingAssembly().GetName().Version}";
            });

            if (!args.Contains("--headless", StringComparer.Ordinal))
                new Thread(Commands.Services.CliLoop.Start).Start();
            app.Run();
        }
        catch (Exception ex) when (ex is not HostAbortedException && ex.Source != "Microsoft.EntityFrameworkCore.Design") // see https://github.com/dotnet/efcore/issues/29923
        {
            Console.WriteLine("Fatal error:");
            Console.WriteLine(ex.ToString());
            Console.WriteLine("Press any key to exit");
            Console.ReadKey();
        }
    }

    /// <summary>
    /// HTTPS certificate: site.crt + site.key (issued by the CA that Phantom GM Tools creates on
    /// each PC), else a site.pfx placed by hand, else a temporary self-signed certificate so the
    /// server still starts (the game will not trust it until GM Tools provides one).
    /// </summary>
    private static X509Certificate2 LoadServerCertificate()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string crt = Path.Combine(dir, "site.crt");
        string key = Path.Combine(dir, "site.key");
        if (File.Exists(crt) && File.Exists(key))
        {
            using X509Certificate2 pem = X509Certificate2.CreateFromPemFile(crt, key);
            // SChannel needs a key it can use from a PKCS#12 blob, so round-trip through it.
            return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
        }

        string pfx = Path.Combine(dir, "site.pfx");
        if (File.Exists(pfx))
        {
            return X509CertificateLoader.LoadPkcs12FromFile(pfx, "");
        }

        Logging.WriteLine("No site.crt/site.key: using a temporary self-signed certificate. Start the server from Phantom GM Tools.", LogType.Warning);
        using RSA rsa = RSA.Create(2048);
        CertificateRequest req = new("CN=Phantom Server", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        SubjectAlternativeNameBuilder san = new();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        req.CertificateExtensions.Add(san.Build());
        using X509Certificate2 temp = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        return X509CertificateLoader.LoadPkcs12(temp.Export(X509ContentType.Pkcs12), null);
    }

    private static void ConfigureDatabaseEarly()
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
        string connectionString = (config.GetConnectionString("PhantomConnection")
            ?? "Data Source=\"(startupDirectory)/phantom.db\"")
            .Replace("(startupDirectory)", AppDomain.CurrentDomain.BaseDirectory);
        string? connectionType = config.GetConnectionString("PhantomConnectionType");
        GameContext.InitializeOptions(connectionString, connectionType);
    }

    private static void CreateDbIfNotExists(IHost host)
    {
        using (var scope = host.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            try
            {
                var context = services.GetRequiredService<GameContext>();
                DbInitializer.Initialize(context);
            }
            catch (Exception ex)
            {
                var logger = services.GetRequiredService<ILogger<Program>>();
                logger.LogError(ex, "An error occurred creating the DB.");
            }
        }
    }

    private static void HandleRqd(HttpContext context)
    {

    }

    private static readonly string LauncherEndpoint = Encoding.UTF8.GetString(Convert.FromBase64String("L25pa2tlX2xhdW5jaGVy"));

    public static string GetCachePathForPath(string path)
    {
        return AppDomain.CurrentDomain.BaseDirectory + "cache/" + path;
    }

}
