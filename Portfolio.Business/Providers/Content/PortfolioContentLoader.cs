using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

using Portfolio.Business.Models;

namespace Portfolio.Business.Providers.Content
{
    /// <summary>
    /// Reads portfolio content (about, exhibits and writings) from a folder of JSON files
    /// </summary>
    /// <remarks>
    /// <para>The folder holds About.json, plus one file per exhibit in Exhibits and one file per writing in Writings, each named by its anchor (e.g., Exhibits/wma.json).</para>
    /// <para>Status comes from location: files in an _archived subfolder are Archived, and all others are Active. Archived exhibits are still loaded, since they stay reachable by ID.</para>
    /// </remarks>
    public static class PortfolioContentLoader
    {
        public const string AboutFileName = "About.json";
        public const string ExhibitsFolderName = "Exhibits";
        public const string WritingsFolderName = "Writings";
        public const string ArchivedFolderName = "_archived";

        public const string ActiveStatus = "Active";
        public const string ArchivedStatus = "Archived";

        private static readonly JsonSerializerOptions _jsonSerializerOptions = new()
        {
            AllowTrailingCommas = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        };

        /// <summary>
        /// Loads and validates the content in a folder
        /// </summary>
        /// <param name="folderFullName">The full path of the content folder</param>
        /// <returns>The portfolio, or <see cref="Models.Portfolio.Error"/> if the folder holds no exhibits</returns>
        /// <exception cref="InvalidDataException">The content is malformed or inconsistent (e.g., duplicate IDs)</exception>
        public static Models.Portfolio Load(string folderFullName)
        {
            var exhibits = LoadItems<Exhibit>(Path.Combine(folderFullName, ExhibitsFolderName), (e, status) => e.Status = status, e => e.Anchor);
            if (exhibits == null)
            {
                return Models.Portfolio.Error();
            }

            var writings = LoadItems<Writing>(Path.Combine(folderFullName, WritingsFolderName), (w, status) => w.Status = status, w => w.Anchor);

            Validate(ExhibitsFolderName, exhibits, e => e.ID, e => e.Anchor);
            Validate(WritingsFolderName, writings, w => w.ID, w => w.Anchor);

            return new Models.Portfolio
            {
                About = Read<About>(Path.Combine(folderFullName, AboutFileName)),
                Exhibits = exhibits.OrderBy(e => e.ID).ToList(),
                Writings = writings?.OrderBy(w => w.ID).ToList()
            };
        }

        // Returns null when there are no files, which matches how a missing configuration section used to bind
        private static List<T> LoadItems<T>(string folderFullName, Action<T, string> setStatus, Func<T, string> getAnchor)
            where T : class
        {
            var files = new List<(string FileFullName, string Status)>();

            if (Directory.Exists(folderFullName))
            {
                files.AddRange(Directory.GetFiles(folderFullName, "*.json").Select(f => (f, ActiveStatus)));

                var archivedFolderFullName = Path.Combine(folderFullName, ArchivedFolderName);
                if (Directory.Exists(archivedFolderFullName))
                {
                    files.AddRange(Directory.GetFiles(archivedFolderFullName, "*.json").Select(f => (f, ArchivedStatus)));
                }
            }

            if (!files.Any())
            {
                return null;
            }

            var items = new List<T>();
            foreach (var (fileFullName, status) in files)
            {
                var item = Read<T>(fileFullName) ?? throw new InvalidDataException($"Content file {fileFullName} is empty");

                var expected = Path.GetFileNameWithoutExtension(fileFullName);
                if (!string.Equals(getAnchor(item), expected, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Content file {fileFullName} has anchor \"{getAnchor(item)}\"; the file must be named by its anchor");
                }

                setStatus(item, status);
                items.Add(item);
            }

            return items;
        }

        private static void Validate<T>(string kind, IEnumerable<T> items, Func<T, int> getID, Func<T, string> getAnchor)
        {
            if (items == null)
            {
                return;
            }

            var duplicateID = items.GroupBy(getID).FirstOrDefault(g => g.Count() > 1);
            if (duplicateID != null)
            {
                throw new InvalidDataException($"{kind} content has more than one item with ID {duplicateID.Key}");
            }

            var duplicateAnchor = items.GroupBy(getAnchor, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (duplicateAnchor != null)
            {
                throw new InvalidDataException($"{kind} content has more than one item with anchor \"{duplicateAnchor.Key}\"");
            }
        }

        private static T Read<T>(string fileFullName)
            where T : class
        {
            if (!File.Exists(fileFullName))
            {
                return null;
            }

            try
            {
                using var stream = File.OpenRead(fileFullName);

                return JsonSerializer.Deserialize<T>(stream, _jsonSerializerOptions);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Content file {fileFullName} isn't valid JSON: {exception.Message}", exception);
            }
        }
    }
}
