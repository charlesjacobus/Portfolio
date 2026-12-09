using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Testing;

using Xunit;

namespace Portfolio.API.Tests
{
    /// <summary>
    /// Compares raw API responses byte-for-byte with snapshots recorded from the API before content moved out of appsettings.json
    /// </summary>
    /// <remarks>
    /// <para>To record new snapshots after an intended change, set the environment variable PORTFOLIO_RECORD_SNAPSHOTS=1 and run the tests once.</para>
    /// </remarks>
    public class ApiSnapshotTests
        : IClassFixture<WebApplicationFactory<Portfolio.Api.Program>>
    {
        private const string RecordVariable = "PORTFOLIO_RECORD_SNAPSHOTS";

        private readonly WebApplicationFactory<Portfolio.Api.Program> _factory;

        public ApiSnapshotTests(WebApplicationFactory<Portfolio.Api.Program> factory)
        {
            _factory = factory;
        }

        public static IEnumerable<object[]> Endpoints()
        {
            yield return new object[] { "api/v1/Portfolio/Exhibits" };
            yield return new object[] { "api/v1/Portfolio/Writings" };

            // Every exhibit, including archived ones (still reachable by ID), plus IDs that do not exist
            foreach (var id in Enumerable.Range(0, 23).Append(999))
            {
                yield return new object[] { $"api/v1/Portfolio/Exhibits/{id}" };
            }

            foreach (var id in Enumerable.Range(1, 6))
            {
                yield return new object[] { $"api/v1/Portfolio/Photos/{id}" };
            }
        }

        [Theory]
        [MemberData(nameof(Endpoints))]
        public async Task Response_MatchesSnapshot(string path)
        {
            var client = _factory.CreateClient();

            var response = await client.GetAsync(path);
            var body = await response.Content.ReadAsByteArrayAsync();

            var actual = $"{(int)response.StatusCode}\n{System.Text.Encoding.UTF8.GetString(body)}";
            var snapshotPath = Path.Combine(SnapshotFolder(), path.Replace('/', '_') + ".json");

            if (Environment.GetEnvironmentVariable(RecordVariable) == "1")
            {
                File.WriteAllText(snapshotPath, actual);
                return;
            }

            Assert.True(File.Exists(snapshotPath), $"Missing snapshot {snapshotPath}");
            Assert.Equal(File.ReadAllText(snapshotPath), actual);
        }

        [Fact]
        public async Task Photo_OutOfRange_ReturnsOneOfThePhotos()
        {
            var client = _factory.CreateClient();

            var sources = new HashSet<string>();
            foreach (var id in Enumerable.Range(1, 6))
            {
                sources.Add(await GetPhotoSource(client, id));
            }

            for (var i = 0; i < 10; i++)
            {
                Assert.Contains(await GetPhotoSource(client, 999), sources);
            }
        }

        private static async Task<string> GetPhotoSource(System.Net.Http.HttpClient client, int id)
        {
            var response = await client.GetAsync($"api/v1/Portfolio/Photos/{id}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

            return document.RootElement.GetProperty("source").GetString();
        }

        private static string SnapshotFolder([CallerFilePath] string sourceFilePath = "")
        {
            return Path.Combine(Path.GetDirectoryName(sourceFilePath), "Snapshots");
        }
    }
}
