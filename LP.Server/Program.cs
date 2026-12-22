using DeepSeek.ApiClient.Extensions;
using LP.Common.Interfaces;
using LP.Entity;
using LP.Entity.Interfaces;
using LP.Entity.Store;
using LP.Server.Extensions;
using LP.Server.OAuth;
using LP.Server.Services;
using LP.Server.Services.Events;
using LP.Server.Services.ImageProcessing;
using LP.Server.Services.Rating;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.DotNet.Scaffolding.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Http.Logging;
using StackExchange.Redis;



namespace LP.Server;
class Program
{
    private const string ApiVersion = "v1";
    private const string ApiName = "StatMonitoring API";

    static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        var imgPath = Path.Combine(builder.Environment.ContentRootPath, "..", "img");
        Directory.CreateDirectory(imgPath);

        imgPath = Path.Combine(builder.Environment.ContentRootPath, "..", "img", "scroll");
        Directory.CreateDirectory(imgPath);

        imgPath = Path.Combine(builder.Environment.ContentRootPath, "..", "img", "back");
        Directory.CreateDirectory(imgPath);

        if (builder.Environment.IsDevelopment())
            builder.WebHost.UseUrls("https://0.0.0.0:7010");
        else
            builder.WebHost.UseUrls("http://0.0.0.0:7010");
        // Logging
        // Ранее были очищены все провайдеры и не добавлены обратно —
        // из-за этого ILogger-сообщения (включая VKID-DIAG) никуда не попадали.
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.IncludeScopes = true;
            options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
        });
        builder.Logging.SetMinimumLevel(LogLevel.Information);

        // Add services to the container.        
        builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var config =
                builder.Configuration.GetConnectionString(builder.Environment.IsDevelopment() ? "RedisLocal" : "Redis");
            return ConnectionMultiplexer.Connect(config);
        });
        //builder.Services.AddStackExchangeRedisCache(options =>
        //{
        //    options.ConnectionMultiplexerFactory = () =>
        //        Task.FromResult(builder.Services
        //            .BuildServiceProvider()
        //            .GetRequiredService<IConnectionMultiplexer>());
        //    options.InstanceName = "LP_";
        //});

        builder.Services.AddSingleton<IDistributedCache>(sp =>
            new RedisCache(new RedisCacheOptions
            {
                InstanceName = "LP_",
                ConnectionMultiplexerFactory = () =>
                    Task.FromResult(sp.GetRequiredService<IConnectionMultiplexer>())
            }));


        var AIkey = builder.Configuration["DeepSeek:Key"];

        //builder.Services.AddDeepSeekClient(builder.Configuration["DeepSeek:Key"]);
        builder.Services.Configure<SmtpConfig>(builder.Configuration.GetSection("Smtp"));
        builder.Services.AddImageProcessingServices(builder.Configuration);

        var connection = builder.Configuration.GetConnectionString("DefaultConnection");
        builder.Services.AddDbContext<ApplicationContext>(
            options =>
            {
                options.UseSqlServer(
                        connection,
                        sqlOptions =>
                        {
                            sqlOptions.MigrationsAssembly("LP.Entity");
                            sqlOptions.EnableRetryOnFailure();
                        })
                    .LogTo(Console.WriteLine, LogLevel.Warning);
                //.LogTo(
                //    msg => Console.WriteLine($"[EF] {msg}"),
                //    new[]
                //    {
                //        DbLoggerCategory.Database.Connection.Name,
                //        DbLoggerCategory.Database.Command.Name
                //    },
                //    LogLevel.Debug);
            },
            ServiceLifetime.Scoped,  // Явно указываем Scoped
            ServiceLifetime.Scoped   // Опции тоже Scoped (обычно так же)
        );
        // Добавьте эти строки для доверия прокси
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });

        builder.Services.Configure<CookiePolicyOptions>(options =>
         {
             options.MinimumSameSitePolicy = SameSiteMode.Lax;
             options.Secure = CookieSecurePolicy.SameAsRequest;
         });
        builder.Services.AddCors(options =>
        {
            //options.AddDefaultPolicy(policy =>
            //{
            //    policy.AllowAnyOrigin();
            //    policy.AllowAnyHeader();
            //    policy.AllowAnyMethod();
            //});
            options.AddPolicy("AllowFrontend", policy =>
            {
                policy.WithOrigins(
                    "https://oauth.telegram.org",
                    //"http://localhost:4200", 
                    //"https://localhost:4200", 
                    //"https://localhost:7010",
                    //"http://localhost",
                    //"https://localhost",
                    "http://127.0.0.1:7010",
                    "https://127.0.0.1:7010",
                    "http://127.0.0.1",
                    "https://127.0.0.1",
                    "https://127.0.0.1:443"
                    );
                policy.AllowAnyHeader();
                policy.AllowAnyMethod();
                policy.AllowCredentials();
            });
        });


        //builder.Services.AddSwaggerGen();
        // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
        builder.Services.AddOpenApi();

        builder.Services.Configure<IdentityOptions>(o =>
        {
            o.Lockout.AllowedForNewUsers = true;
            o.User.RequireUniqueEmail = true;
        });

        builder.Services.AddAppAuthentication(builder.Configuration);

        //builder.Services.AddAuthentication(o =>
        //    {
        //        o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        //    })
        //    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, o =>
        //    {
        //        o.Cookie.Name = "auth"; // имя куки
        //        o.Cookie.HttpOnly = true;
        //        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        //        o.Cookie.SameSite = SameSiteMode.Lax;
        //        o.Cookie.Domain = null;
        //        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        //        o.SlidingExpiration = true;
        //        o.AccessDeniedPath = "/NoRights";
        //        o.LoginPath = "/auth";
        //    });


        builder.Services.AddAuthorization(o =>
        {
            o.DefaultPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()        // ← ключевое
                .AddAuthenticationSchemes(CookieAuthenticationDefaults.AuthenticationScheme)
                .Build();
        });



        builder.Services.AddMemoryCache();
        builder.Services.AddHttpClient();
        //builder.Services.Configure<OAuthOptions>(builder.Configuration.GetSection("OAuth"));
        //builder.Services.AddSingleton<GoogleProvider>();
        //builder.Services.AddSingleton<MailruProvider>();
        //builder.Services.AddSingleton<VkProvider>();
        //builder.Services.AddSingleton<IOAuthProvider>(x=>x.GetRequiredService<GoogleProvider>());
        //builder.Services.AddSingleton<IOAuthProvider>(x => x.GetRequiredService<MailruProvider>());
        //builder.Services.AddSingleton<IEnumerable<IOAuthProvider>>(x => x.GetServices<IOAuthProvider>());
        builder.Services.AddSingleton<LocalAIService>();
        //builder.Services.AddSingleton<AIAnalyzerService>();
        builder.Services.AddScoped<IUserStore, UserStore>();
        builder.Services.AddScoped<ICityLoader, CityLoader>();
        builder.Services.AddScoped<IAuthService, AuthService>();
        builder.Services.AddScoped<ILikeRestrictionService, LikeRestrictionService>();
        builder.Services.AddScoped<IDialogStartersService, DialogStartersService>();
        builder.Services.AddScoped<IMeetingRouteService, MeetingRouteService>();
        builder.Services.AddScoped<LP.Common.JwtTokenParser>();
        builder.Services.AddScoped<InterestsStore>();
        builder.Services.AddScoped<IRatingService, RatingService>();
        builder.Services.AddSingleton<IEmailService, EmailService>();
        builder.Services.AddHostedService<EmptyChatCleanupService>();

        builder.Services.AddScoped<IEventSourceProvider, RssEventSourceProvider>();
        builder.Services.AddScoped<IEventSourceProvider, JsonEventSourceProvider>();
        builder.Services.AddScoped<IEventSourceProvider, ManualEventSourceProvider>();
        builder.Services.AddScoped<EventSlugService>();
        builder.Services.AddScoped<EventImportService>();
        builder.Services.AddHostedService<EventImportBackgroundService>();

        //builder.Services.AddHttpClient<GoogleProvider>().AddLogger<IHttpClientLogger>();   // 

        builder.Services.AddControllers();

        var app = builder.Build();
        if (app.Environment.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
            app.MapOpenApi();

            //app.UseSwagger();
            //app.UseSwaggerUI(o =>
            //{
            //    o.RoutePrefix = "swagger";
            //    o.SwaggerEndpoint($"{ApiVersion}/swagger.json", ApiName);
            //    o.DisplayOperationId();
            //    o.DisplayRequestDuration();
            //    o.OAuthClientId("swagger-ui");
            //});
            //app.MapEndpoints(endpoints =>
            //{
            //    // Your own endpoints go here, and then...
            //    endpoints.MapSwagger();
            //});
        }
        else
        {
            // This helps force HTTPS internally
            app.UseHsts();
        }
        app.UseHttpsRedirection();

        app.Use(async (context, next) =>
        {
            // Логируем ВСЕ запросы для отладки OAuth
            if (context.Request.Path.StartsWithSegments("/api/oauth/google"))
            {
                Console.WriteLine("");
                Console.WriteLine("==========================================");
                Console.WriteLine($"📡 REQUEST: {context.Request.Method} {context.Request.Path}");
                Console.WriteLine($"🌐 Full URL: {context.Request.GetEncodedUrl()}");
                Console.WriteLine($"🔗 Scheme: {context.Request.Scheme}");
                Console.WriteLine($"🏠 Host: {context.Request.Host}");
                Console.WriteLine($"📍 Path: {context.Request.Path}");
                Console.WriteLine($"❓ Query String: {context.Request.QueryString}");

                // Выводим все query параметры
                if (context.Request.Query.Any())
                {
                    Console.WriteLine("📋 Query Parameters:");
                    foreach (var query in context.Request.Query)
                    {
                        Console.WriteLine($"   - {query.Key} = {query.Value}");
                    }
                }
                else
                {
                    Console.WriteLine("📋 Query Parameters: (none)");
                }

                // Выводим все cookies
                if (context.Request.Cookies.Any())
                {
                    Console.WriteLine("🍪 Cookies:");
                    foreach (var cookie in context.Request.Cookies)
                    {
                        Console.WriteLine($"   - {cookie.Key} = {cookie.Value}");
                    }
                }

                Console.WriteLine("==========================================");
                Console.WriteLine("");
            }

            await next();
        });

        //app.UseCors(b => b.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
        app.UseRouting();
        //app.UseCookiePolicy();
        app.UseCors("AllowFrontend");
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(
                Path.Combine(builder.Environment.ContentRootPath, "..", "img")),
            RequestPath = "/img"
        });

        //using (var scope = app.Services.CreateScope())
        //{
        //    var cityLoader = scope.ServiceProvider.GetRequiredService<ICityLoader>();
        //    var count = await cityLoader.LoadFromTextFileAsync(@"d:\\Work\\LP\\LP.Entity\\Need\\goroda.txt");
        //    Console.WriteLine($"Loaded {count} cities");
        //}

        Console.WriteLine("Server");

        await app.RunAsync();
    }
}
