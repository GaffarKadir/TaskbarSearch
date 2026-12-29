using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace TaskbarSearch
{
    [DataContract]
    internal sealed class WebsiteEntry
    {
        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public string DisplayName { get; set; }

        [DataMember(Order = 3)]
        public string Category { get; set; }

        [DataMember(Order = 4)]
        public string HomepageUrl { get; set; }

        [DataMember(Order = 5)]
        public string SearchUrlTemplate { get; set; }

        [DataMember(Order = 6)]
        public string BuiltInLogoKey { get; set; }

        [DataMember(Order = 7)]
        public string FaviconUrl { get; set; }

        [DataMember(Order = 8)]
        public string AccentHex { get; set; }

        [DataMember(Order = 9)]
        public bool AutoSubmit { get; set; }

        [DataMember(Order = 10)]
        public string AutoSubmitWindowTitle { get; set; }

        public string Placeholder => $"Type to search {DisplayName}...";

        public string DisplayHost
        {
            get
            {
                if (Uri.TryCreate(HomepageUrl, UriKind.Absolute, out Uri uri))
                {
                    string host = uri.Host;
                    return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host.Substring(4) : host;
                }
                return HomepageUrl ?? string.Empty;
            }
        }
    }

    internal sealed class WebsiteStore
    {
        private readonly string _storageFilePath;
        private readonly string _legacyStorageFilePath;

        public WebsiteStore()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "TaskbarSearch");
            _storageFilePath = Path.Combine(dir, "websites.json");
            _legacyStorageFilePath = Path.Combine(appData, "YoutubeTaskbarSearch", "websites.json");
        }

        public List<WebsiteEntry> GetDefaultWebsites()
        {
            return new List<WebsiteEntry>
            {
                new WebsiteEntry
                {
                    Id = "youtube",
                    DisplayName = "YouTube",
                    Category = "Video",
                    BuiltInLogoKey = "LogoYoutube",
                    HomepageUrl = "https://www.youtube.com",
                    SearchUrlTemplate = "https://www.youtube.com/results?search_query={query}",
                    AccentHex = "#FF0000",
                    AutoSubmit = false
                },
                new WebsiteEntry
                {
                    Id = "google",
                    DisplayName = "Google",
                    Category = "Search",
                    BuiltInLogoKey = "LogoGoogle",
                    HomepageUrl = "https://www.google.com",
                    SearchUrlTemplate = "https://www.google.com/search?q={query}",
                    AccentHex = "#4285F4",
                    AutoSubmit = false
                },
                new WebsiteEntry
                {
                    Id = "chatgpt",
                    DisplayName = "ChatGPT",
                    Category = "AI",
                    BuiltInLogoKey = "LogoChatGPT",
                    HomepageUrl = "https://chatgpt.com",
                    SearchUrlTemplate = "https://chatgpt.com/?q={query}",
                    AccentHex = "#10A37F",
                    AutoSubmit = false
                },
                new WebsiteEntry
                {
                    Id = "gemini",
                    DisplayName = "Google Gemini",
                    Category = "AI",
                    BuiltInLogoKey = "LogoGemini",
                    HomepageUrl = "https://gemini.google.com/app",
                    SearchUrlTemplate = "https://gemini.google.com/app",
                    AccentHex = "#8E75FF",
                    AutoSubmit = false
                },
                new WebsiteEntry
                {
                    Id = "claude",
                    DisplayName = "Claude",
                    Category = "AI",
                    BuiltInLogoKey = "LogoClaude",
                    HomepageUrl = "https://claude.ai",
                    SearchUrlTemplate = "https://claude.ai/new?q={query}",
                    AccentHex = "#D97757",
                    AutoSubmit = false
                },
                new WebsiteEntry
                {
                    Id = "perplexity",
                    DisplayName = "Perplexity AI",
                    Category = "AI Search",
                    BuiltInLogoKey = "LogoPerplexity",
                    HomepageUrl = "https://www.perplexity.ai",
                    SearchUrlTemplate = "https://www.perplexity.ai/search?q={query}",
                    AccentHex = "#20B2AA",
                    AutoSubmit = false
                },
                new WebsiteEntry
                {
                    Id = "deepseek",
                    DisplayName = "DeepSeek",
                    Category = "AI",
                    BuiltInLogoKey = "LogoDeepSeek",
                    HomepageUrl = "https://chat.deepseek.com",
                    SearchUrlTemplate = "https://chat.deepseek.com",
                    AccentHex = "#4D6BFE",
                    AutoSubmit = false
                }
            };
        }

        public List<WebsiteEntry> Load()
        {
            try
            {
                if (!File.Exists(_storageFilePath))
                {
                    // Migrate saved user websites from previous app folder if present
                    if (File.Exists(_legacyStorageFilePath))
                    {
                        string dir = Path.GetDirectoryName(_storageFilePath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            Directory.CreateDirectory(dir);
                        File.Copy(_legacyStorageFilePath, _storageFilePath, true);
                    }
                    else
                    {
                        List<WebsiteEntry> defaults = GetDefaultWebsites();
                        Save(defaults);
                        return defaults;
                    }
                }

                byte[] bytes = File.ReadAllBytes(_storageFilePath);
                using (var ms = new MemoryStream(bytes))
                {
                    var serializer = new DataContractJsonSerializer(typeof(List<WebsiteEntry>));
                    var loaded = serializer.ReadObject(ms) as List<WebsiteEntry>;
                    if (loaded != null)
                    {
                        if (UpgradeBuiltInTemplates(loaded))
                            Save(loaded);
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to defaults if the file is unreadable/corrupt
            }

            return GetDefaultWebsites();
        }

        /// <summary>
        /// Ensures existing saved built-in entries receive updated search templates without
        /// altering user removals, ordering, or custom websites.
        /// </summary>
        private bool UpgradeBuiltInTemplates(List<WebsiteEntry> entries)
        {
            bool changed = false;
            var defaultsById = new Dictionary<string, WebsiteEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (WebsiteEntry d in GetDefaultWebsites())
                defaultsById[d.Id] = d;

            foreach (WebsiteEntry site in entries)
            {
                if (site.Id != null && defaultsById.TryGetValue(site.Id, out WebsiteEntry def))
                {
                    if (!string.Equals(site.SearchUrlTemplate, def.SearchUrlTemplate, StringComparison.Ordinal))
                    {
                        site.SearchUrlTemplate = def.SearchUrlTemplate;
                        changed = true;
                    }
                    if (site.AutoSubmit)
                    {
                        site.AutoSubmit = false;
                        changed = true;
                    }
                }
            }

            return changed;
        }

        public void Save(List<WebsiteEntry> websites)
        {
            try
            {
                string dir = Path.GetDirectoryName(_storageFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var serializer = new DataContractJsonSerializer(typeof(List<WebsiteEntry>));
                using (var ms = new MemoryStream())
                {
                    serializer.WriteObject(ms, websites ?? new List<WebsiteEntry>());
                    File.WriteAllText(_storageFilePath, Encoding.UTF8.GetString(ms.ToArray()), Encoding.UTF8);
                }
            }
            catch
            {
                // Non-fatal: keep in-memory state working even if disk write fails
            }
        }

        public static bool ValidateAndNormalizeUrl(string rawUrl, out string normalizedUrl, out string host, out string error)
        {
            normalizedUrl = null;
            host = null;
            error = null;

            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                error = "Please enter a website URL.";
                return false;
            }

            string candidate = rawUrl.Trim();
            if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                candidate = "https://" + candidate;
            }

            // Temporarily replace {query} / {0} placeholders so custom search templates validate cleanly
            string validationCandidate = candidate
                .Replace("{query}", "query")
                .Replace("{QUERY}", "query")
                .Replace("{0}", "query");

            if (!Uri.TryCreate(validationCandidate, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                error = "Please enter a valid http:// or https:// URL.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(uri.Host) ||
                (!uri.Host.Contains(".") && !uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
            {
                error = "URL must include a valid domain (e.g., example.com).";
                return false;
            }

            normalizedUrl = candidate;
            host = uri.Host;
            return true;
        }

        public static string NormalizeForComparison(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return string.Empty;

            string cleaned = url.Trim()
                .Replace("{query}", "")
                .Replace("{QUERY}", "")
                .Replace("{0}", "");

            if (Uri.TryCreate(cleaned, UriKind.Absolute, out Uri uri))
            {
                string host = uri.Host.ToLowerInvariant();
                if (host.StartsWith("www."))
                    host = host.Substring(4);
                string path = uri.AbsolutePath.TrimEnd('/').ToLowerInvariant();
                return host + path;
            }

            return cleaned.TrimEnd('/').ToLowerInvariant();
        }

        public static bool IsDuplicate(IEnumerable<WebsiteEntry> existing, string displayName, string normalizedUrl, out string reason)
        {
            reason = null;
            if (existing == null)
                return false;

            string trimmedName = (displayName ?? string.Empty).Trim();
            string targetUrlKey = NormalizeForComparison(normalizedUrl);

            foreach (WebsiteEntry site in existing)
            {
                if (string.Equals(site.DisplayName?.Trim(), trimmedName, StringComparison.OrdinalIgnoreCase))
                {
                    reason = $"A website named \"{trimmedName}\" already exists.";
                    return true;
                }

                if (string.Equals(NormalizeForComparison(site.HomepageUrl), targetUrlKey, StringComparison.OrdinalIgnoreCase))
                {
                    reason = "This website URL is already in your list.";
                    return true;
                }
            }

            return false;
        }

        public static string BuildFaviconUrl(string host)
        {
            return $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(host)}&sz=64";
        }

        public static WebsiteEntry CreateCustomEntry(string displayName, string normalizedUrl, string host)
        {
            bool hasPlaceholder = normalizedUrl.IndexOf("{query}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  normalizedUrl.Contains("{0}");
            string homepage = hasPlaceholder
                ? $"https://{host}"
                : normalizedUrl;

            string searchTemplate = SearchService.ResolveDefaultSearchTemplate(normalizedUrl, host);

            return new WebsiteEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                DisplayName = displayName.Trim(),
                Category = "Custom",
                HomepageUrl = homepage,
                SearchUrlTemplate = searchTemplate,
                BuiltInLogoKey = null,
                FaviconUrl = BuildFaviconUrl(host),
                AccentHex = "#4D6BFE",
                AutoSubmit = false
            };
        }
    }
}
