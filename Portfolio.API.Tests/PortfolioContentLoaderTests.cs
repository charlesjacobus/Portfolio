using System;
using System.IO;
using System.Linq;
using System.Threading;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

using Portfolio.Business.Providers.Content;

using Xunit;

namespace Portfolio.API.Tests
{
    public sealed class PortfolioContentLoaderTests
        : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "PortfolioContent." + Guid.NewGuid().ToString("N"));

        public PortfolioContentLoaderTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "Exhibits", "_archived"));
            Directory.CreateDirectory(Path.Combine(_folder, "Writings"));
        }

        public void Dispose()
        {
            Directory.Delete(_folder, true);
        }

        [Fact]
        public void Load_SetsStatusFromFolder()
        {
            WriteExhibit("Exhibits/one.json", 1, "one");
            WriteExhibit("Exhibits/_archived/two.json", 2, "two");

            var portfolio = PortfolioContentLoader.Load(_folder);

            Assert.Equal(new[] { "Active", "Archived" }, portfolio.Exhibits.Select(e => e.Status));
        }

        [Fact]
        public void Load_WithoutExhibits_ReturnsErrorPortfolio()
        {
            var portfolio = PortfolioContentLoader.Load(_folder);

            Assert.Equal(-1, portfolio.Exhibits.Single().ID);
        }

        [Fact]
        public void Load_WithDuplicateID_Throws()
        {
            WriteExhibit("Exhibits/one.json", 1, "one");
            WriteExhibit("Exhibits/_archived/two.json", 1, "two");

            Assert.Throws<InvalidDataException>(() => PortfolioContentLoader.Load(_folder));
        }

        [Fact]
        public void Load_WithFileNotNamedByAnchor_Throws()
        {
            WriteExhibit("Exhibits/one.json", 1, "uno");

            Assert.Throws<InvalidDataException>(() => PortfolioContentLoader.Load(_folder));
        }

        [Fact]
        public void Load_WithInvalidJson_Throws()
        {
            File.WriteAllText(Path.Combine(_folder, "Exhibits", "one.json"), "{ \"ID\": ");

            Assert.Throws<InvalidDataException>(() => PortfolioContentLoader.Load(_folder));
        }

        [Fact]
        public void Provider_ReloadsChangedContent_AndKeepsLastGoodContentOnError()
        {
            WriteExhibit("Exhibits/one.json", 1, "one");

            using var provider = CreateProvider();
            Assert.Equal("one", provider.Portfolio.Exhibits.Single().Name);

            WriteExhibit("Exhibits/one.json", 1, "one", "changed");
            Assert.True(SpinWait.SpinUntil(() => provider.Portfolio.Exhibits.Single().Name == "changed", TimeSpan.FromSeconds(10)));

            var lastGood = provider.Portfolio;
            File.WriteAllText(Path.Combine(_folder, "Exhibits", "one.json"), "{ broken");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.Same(lastGood, provider.Portfolio);
        }

        private PortfolioContentProvider CreateProvider()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string> { ["Content:FolderName"] = _folder })
                .Build();

            return new PortfolioContentProvider(configuration, new TestHostEnvironment(), NullLogger<PortfolioContentProvider>.Instance);
        }

        private void WriteExhibit(string relativePath, int id, string anchor, string name = null)
        {
            File.WriteAllText(Path.Combine(_folder, relativePath), $"{{ \"ID\": {id}, \"Name\": \"{name ?? anchor}\", \"Anchor\": \"{anchor}\", \"Works\": [] }}");
        }

        private sealed class TestHostEnvironment
            : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = "Test";

            public string ApplicationName { get; set; } = "Portfolio.API.Tests";

            public string ContentRootPath { get; set; } = Path.GetTempPath();

            public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
        }
    }
}
