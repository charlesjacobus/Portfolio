using System;
using System.IO;
using System.Linq;
using System.Reflection;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

using Portfolio.Api.Builders;
using Portfolio.Business.Models;
using Portfolio.Business.Providers.Content;
using Portfolio.Business.Services;
using Portfolio.Business.Services.Health;
using Portfolio.Business.Serializers;

namespace Portfolio.Api
{
    public class Startup
    {
        const string AllowCrossProjectOrigins = "_allowCrossProjectOrigins";

        public Startup(IConfiguration configuration, IWebHostEnvironment environment)
        {
            Configuration = configuration;
            Environment = environment;
        }

        public IConfiguration Configuration { get; }

        public IWebHostEnvironment Environment { get; }

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            var keyStorageFolderFullName = Configuration.GetValue<string>("ApplicationSettings:KeyStorageFolderFullName");
            if (!string.IsNullOrWhiteSpace(keyStorageFolderFullName) && Directory.Exists(keyStorageFolderFullName))
            {
                services
                    .AddDataProtection()
                    .PersistKeysToFileSystem(new DirectoryInfo(keyStorageFolderFullName));
            }

            services.AddControllers().AddJsonOptions(options => 
                options.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);

            // Browsers may call the API only from the configured site hosts, plus any localhost port while debugging
            var allowedOriginHosts = Configuration.GetSection("Cors:AllowedOriginHosts").Get<string[]>() ?? [];
            var allowLocalhost = Environment.IsDevelopment();

            services.AddCors(options =>
            {
                options.AddPolicy(AllowCrossProjectOrigins,
                    builder =>
                    {
                        builder
                            .SetIsOriginAllowed(origin => IsOriginAllowed(origin, allowedOriginHosts, allowLocalhost))
                            .AllowAnyMethod()
                            .AllowAnyHeader();
                    });
            });

            // Portfolio content (about, exhibits and writings) is read from JSON files and held in memory; see PortfolioContentProvider
            services.AddSingleton<IPortfolioContentProvider, PortfolioContentProvider>();
            services.AddSingleton<IPortfolioService, PortfolioService>();
            services.AddSingleton<ILeetService, LeetService>();
            services.AddSingleton<IExhibitService, ExhibitService>();
            services.AddScoped<IHealthServices, HealthServices>();
            services.AddSingleton<ISerializer<Leet>, LeetSerializer>();
            services.AddSingleton<ISerializer<Shape>, ShapeSerializer>();
            services.AddSingleton<IWritingService, WritingService>();
            services.AddSingleton<PortfolioRepresentationBuilder, PortfolioRepresentationBuilder>();

            services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", new OpenApiInfo
                {
                    Version = "v1",
                    Title = "Portfolio API",
                    Description = "Charles Jacobus Selected Work",
                    TermsOfService = null,
                    Contact = new OpenApiContact
                    {
                        Name = "Charles Jacobus",
                        Email = "charleshenryjacobus@gmail.com",
                        Url = new Uri("https://www.instagram.com/charleshenryjacobus/")
                    }
                    //License = new OpenApiLicense
                    //
                    //    Name = "Use under LICX",
                    //    Url = new Uri("https://example.com/license"),
                    //}
                });

                var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
                var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
                c.IncludeXmlComments(xmlPath);
            });
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            // Load content at startup, so that the first request is fast and a content problem fails the startup rather than a request
            app.ApplicationServices.GetRequiredService<IPortfolioContentProvider>();

            app.UseRouting();

            // app.UseAuthorization();

            app.UseCors(AllowCrossProjectOrigins);

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
            });

            app.UseSwagger();
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "Portfolio API");
                c.RoutePrefix = string.Empty;
            });
        }

        private static bool IsOriginAllowed(string origin, string[] allowedOriginHosts, bool allowLocalhost)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            {
                return false;
            }

            // Loopback covers localhost and 127.0.0.1 on any port (e.g., the web host and the Angular dev server)
            if (allowLocalhost && uri.IsLoopback)
            {
                return true;
            }

            return allowedOriginHosts.Any(host => string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase));
        }
    }
}
