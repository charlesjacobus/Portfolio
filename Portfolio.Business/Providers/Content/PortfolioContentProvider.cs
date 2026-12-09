using System;
using System.IO;
using System.Threading;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace Portfolio.Business.Providers.Content
{
    public interface IPortfolioContentProvider
    {
        /// <summary>
        /// The current content, held in memory
        /// </summary>
        Models.Portfolio Portfolio { get; }
    }

    /// <summary>
    /// Holds portfolio content in memory, loaded once at startup from JSON files, and optionally reloaded when those files change
    /// </summary>
    /// <remarks>
    /// <para>Settings: Content:FolderName (default "Content", relative to the content root) and Content:ReloadOnChange (default true).</para>
    /// <para>A reload swaps in a complete, validated snapshot; if the changed files fail to load, then the previous snapshot is kept and the error is logged.</para>
    /// <para>Note that this provider is registered as a singleton.</para>
    /// </remarks>
    public sealed class PortfolioContentProvider
        : IPortfolioContentProvider, IDisposable
    {
        private static readonly TimeSpan ReloadDelay = TimeSpan.FromMilliseconds(500); // Editors and file copies raise several change events per save

        private readonly string _folderFullName;
        private readonly ILogger<PortfolioContentProvider> _logger;
        private readonly PhysicalFileProvider _fileProvider;
        private readonly IDisposable _changeRegistration;
        private readonly Timer _reloadTimer;

        private volatile Models.Portfolio _portfolio;

        public PortfolioContentProvider(IConfiguration configuration, IHostEnvironment environment, ILogger<PortfolioContentProvider> logger)
        {
            _logger = logger;

            var folderName = configuration.GetValue<string>("Content:FolderName");
            _folderFullName = Path.GetFullPath(Path.Combine(environment.ContentRootPath, string.IsNullOrWhiteSpace(folderName) ? "Content" : folderName));

            // Load eagerly, so that a content problem surfaces at startup rather than on a request
            _portfolio = PortfolioContentLoader.Load(_folderFullName);

            _logger.LogInformation("Loaded portfolio content from {Folder}", _folderFullName);

            if (configuration.GetValue("Content:ReloadOnChange", true) && Directory.Exists(_folderFullName))
            {
                _reloadTimer = new Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
                _fileProvider = new PhysicalFileProvider(_folderFullName);
                _changeRegistration = ChangeToken.OnChange(
                    () => _fileProvider.Watch("**/*.json"),
                    () => _reloadTimer.Change(ReloadDelay, Timeout.InfiniteTimeSpan));
            }
        }

        public Models.Portfolio Portfolio => _portfolio;

        public void Dispose()
        {
            _changeRegistration?.Dispose();
            _reloadTimer?.Dispose();
            _fileProvider?.Dispose();
        }

        private void Reload()
        {
            try
            {
                _portfolio = PortfolioContentLoader.Load(_folderFullName);

                _logger.LogInformation("Reloaded portfolio content from {Folder}", _folderFullName);
            }
            catch (Exception exception) when (exception is InvalidDataException || exception is IOException || exception is UnauthorizedAccessException)
            {
                _logger.LogError(exception, "Kept the previous portfolio content, because the content in {Folder} failed to load", _folderFullName);
            }
        }
    }
}
