using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

namespace TaskbarSearch
{
    internal enum SearchDeliveryMode
    {
        /// <summary>
        /// Platform natively executes the search via URL query parameters (Google, YouTube, Perplexity, custom templates).
        /// </summary>
        DirectUrlSearch = 0,

        /// <summary>
        /// Platform officially supports pre-filling the prompt via URL parameter (ChatGPT, Claude).
        /// Also copies the query to clipboard as a reliable fallback.
        /// </summary>
        UrlPromptPrefill = 1,

        /// <summary>
        /// Platform does not support URL-based prompt submission (Gemini, DeepSeek).
        /// Waits for the page and prompt input to load via Windows UI Automation, pastes the query, and submits once.
        /// </summary>
        ClipboardHandoff = 2
    }

    internal sealed class SearchExecutionResult
    {
        public bool Success { get; set; }
        public string LaunchedUrl { get; set; }
        public SearchDeliveryMode ModeUsed { get; set; }
        public string StatusNotice { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// Centralized search-handling service for all built-in platforms and user-added custom websites.
    /// </summary>
    internal sealed class SearchService
    {
        private static readonly Dictionary<string, string> KnownDomainSearchTemplates =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "google.com", "https://www.google.com/search?q={query}" },
                { "youtube.com", "https://www.youtube.com/results?search_query={query}" },
                { "chatgpt.com", "https://chatgpt.com/?q={query}" },
                { "claude.ai", "https://claude.ai/new?q={query}" },
                { "perplexity.ai", "https://www.perplexity.ai/search?q={query}" },
                { "github.com", "https://github.com/search?q={query}" },
                { "wikipedia.org", "https://en.wikipedia.org/w/index.php?search={query}" },
                { "en.wikipedia.org", "https://en.wikipedia.org/w/index.php?search={query}" },
                { "reddit.com", "https://www.reddit.com/search/?q={query}" },
                { "stackoverflow.com", "https://stackoverflow.com/search?q={query}" },
                { "bing.com", "https://www.bing.com/search?q={query}" },
                { "duckduckgo.com", "https://duckduckgo.com/?q={query}" },
                { "amazon.com", "https://www.amazon.com/s?k={query}" },
                { "npmjs.com", "https://www.npmjs.com/search?q={query}" },
                { "pypi.org", "https://pypi.org/search/?q={query}" }
            };

        private static readonly string[] GeminiWindowHints = new[] { "Gemini" };
        private static readonly string[] GeminiInputHints = new[] { "Enter a prompt", "Ask Gemini", "Prompt" };

        private static readonly string[] DeepSeekWindowHints = new[] { "DeepSeek" };
        private static readonly string[] DeepSeekInputHints = new[] { "Message DeepSeek", "Ask anything", "Send a message" };

        private static readonly string[] BrowserAddressBarHints = new[]
        {
            "Address and search bar",
            "Search or enter web address",
            "Search with Google or enter address",
            "Omnibox"
        };

        private CancellationTokenSource _activeAutomationCts;
        private readonly object _automationLock = new object();

        public static string ResolveDefaultSearchTemplate(string normalizedUrl, string host)
        {
            if (!string.IsNullOrWhiteSpace(normalizedUrl) &&
                (normalizedUrl.IndexOf("{query}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 normalizedUrl.Contains("{0}")))
            {
                return normalizedUrl;
            }

            string cleanHost = (host ?? string.Empty).Trim().ToLowerInvariant();
            if (cleanHost.StartsWith("www."))
                cleanHost = cleanHost.Substring(4);

            if (KnownDomainSearchTemplates.TryGetValue(cleanHost, out string knownTemplate))
                return knownTemplate;

            return $"https://www.google.com/search?q=site%3A{Uri.EscapeDataString(cleanHost)}+{{query}}";
        }

        public static SearchDeliveryMode ResolveDeliveryMode(WebsiteEntry entry)
        {
            if (entry == null)
                return SearchDeliveryMode.DirectUrlSearch;

            string id = (entry.Id ?? string.Empty).Trim().ToLowerInvariant();
            string host = (entry.DisplayHost ?? string.Empty).Trim().ToLowerInvariant();

            if (id == "gemini" || host.Equals("gemini.google.com", StringComparison.OrdinalIgnoreCase))
                return SearchDeliveryMode.ClipboardHandoff;

            if (id == "deepseek" || host.Equals("chat.deepseek.com", StringComparison.OrdinalIgnoreCase))
                return SearchDeliveryMode.ClipboardHandoff;

            if (id == "chatgpt" || host.Equals("chatgpt.com", StringComparison.OrdinalIgnoreCase) ||
                id == "claude" || host.Equals("claude.ai", StringComparison.OrdinalIgnoreCase))
                return SearchDeliveryMode.UrlPromptPrefill;

            return SearchDeliveryMode.DirectUrlSearch;
        }

        /// <summary>
        /// Builds the properly UTF-8 percent-encoded URL for a query (supporting English, spaces,
        /// special characters, and Unicode/Bengali text) or returns the homepage for empty queries.
        /// </summary>
        public static string BuildTargetUrl(WebsiteEntry entry, string rawQuery, out SearchDeliveryMode modeUsed)
        {
            modeUsed = ResolveDeliveryMode(entry);

            if (entry == null)
                return string.Empty;

            string query = (rawQuery ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(query))
                return entry.HomepageUrl;

            if (modeUsed == SearchDeliveryMode.ClipboardHandoff)
                return entry.HomepageUrl;

            string encoded = Uri.EscapeDataString(query);
            string template = !string.IsNullOrWhiteSpace(entry.SearchUrlTemplate)
                ? entry.SearchUrlTemplate
                : ResolveDefaultSearchTemplate(entry.HomepageUrl, entry.DisplayHost);

            if (template.IndexOf("{query}", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ReplaceCaseInsensitive(template, "{query}", encoded);
            }

            if (template.Contains("{0}"))
            {
                return template.Replace("{0}", encoded);
            }

            return $"https://www.google.com/search?q=site%3A{Uri.EscapeDataString(entry.DisplayHost)}+{encoded}";
        }

        public SearchExecutionResult Execute(WebsiteEntry entry, string rawQuery)
        {
            if (entry == null)
            {
                return new SearchExecutionResult
                {
                    Success = false,
                    ErrorMessage = "No website is currently selected."
                };
            }

            string query = (rawQuery ?? string.Empty).Trim();
            string targetUrl = BuildTargetUrl(entry, query, out SearchDeliveryMode modeUsed);

            try
            {
                string statusNotice = null;

                if (!string.IsNullOrEmpty(query))
                {
                    if (modeUsed == SearchDeliveryMode.ClipboardHandoff)
                    {
                        TrySetClipboardText(query);
                        statusNotice = $"Sending to {entry.DisplayName}...";
                    }
                    else if (modeUsed == SearchDeliveryMode.UrlPromptPrefill)
                    {
                        TrySetClipboardText(query);
                    }
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = targetUrl,
                    UseShellExecute = true
                });

                if (!string.IsNullOrEmpty(query) && modeUsed == SearchDeliveryMode.ClipboardHandoff)
                {
                    StartBrowserPromptSubmission(entry, query);
                }

                return new SearchExecutionResult
                {
                    Success = true,
                    LaunchedUrl = targetUrl,
                    ModeUsed = modeUsed,
                    StatusNotice = statusNotice
                };
            }
            catch (Exception ex)
            {
                return new SearchExecutionResult
                {
                    Success = false,
                    LaunchedUrl = targetUrl,
                    ModeUsed = modeUsed,
                    ErrorMessage = ex.Message
                };
            }
        }

        private void StartBrowserPromptSubmission(WebsiteEntry entry, string query)
        {
            CancellationToken token;
            lock (_automationLock)
            {
                if (_activeAutomationCts != null)
                {
                    try { _activeAutomationCts.Cancel(); } catch { }
                    _activeAutomationCts.Dispose();
                }
                _activeAutomationCts = new CancellationTokenSource();
                token = _activeAutomationCts.Token;
            }

            bool isGemini = string.Equals(entry.Id, "gemini", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(entry.DisplayHost, "gemini.google.com", StringComparison.OrdinalIgnoreCase);

            string[] windowHints = isGemini ? GeminiWindowHints : DeepSeekWindowHints;
            string[] inputHints = isGemini ? GeminiInputHints : DeepSeekInputHints;

            Task.Run(() => AutoFillAndSubmitPromptAsync(windowHints, inputHints, query, token), token);
        }

        private async Task AutoFillAndSubmitPromptAsync(string[] windowTitleHints, string[] inputNameHints, string query, CancellationToken token)
        {
            try
            {
                // 1. Wait for the browser window displaying Gemini or DeepSeek (up to 15 seconds)
                IntPtr browserHwnd = IntPtr.Zero;
                DateTime windowDeadline = DateTime.UtcNow.AddSeconds(15);

                while (DateTime.UtcNow < windowDeadline && !token.IsCancellationRequested)
                {
                    await Task.Delay(350, token).ConfigureAwait(false);
                    browserHwnd = FindVisibleWindowByTitleHints(windowTitleHints);
                    if (browserHwnd != IntPtr.Zero)
                        break;
                }

                if (browserHwnd == IntPtr.Zero || token.IsCancellationRequested)
                    return;

                // Give the SPA initial hydration time before scanning UI Automation tree
                await Task.Delay(700, token).ConfigureAwait(false);

                // 2. Poll UI Automation until the actual prompt input element is loaded, visible, and enabled (up to 12 seconds)
                AutomationElement promptElement = null;
                DateTime inputDeadline = DateTime.UtcNow.AddSeconds(12);

                while (DateTime.UtcNow < inputDeadline && !token.IsCancellationRequested)
                {
                    promptElement = FindPromptInputElement(browserHwnd, inputNameHints);
                    if (promptElement != null)
                        break;

                    await Task.Delay(400, token).ConfigureAwait(false);
                }

                if (promptElement == null || token.IsCancellationRequested)
                    return;

                // 3. Ensure clipboard holds the exact query (handles consecutive searches cleanly)
                EnsureClipboardTextOnSta(query);

                // 4. Focus the browser window (without un-maximizing it) and focus the exact prompt input
                FocusWindowCleanly(browserHwnd);
                await Task.Delay(180, token).ConfigureAwait(false);

                if (token.IsCancellationRequested)
                    return;

                // Re-verify the target window is foreground before sending any input
                if (!WindowMatchesHints(GetForegroundWindow(), windowTitleHints))
                    return;

                TryFocusPromptElement(promptElement);
                await Task.Delay(150, token).ConfigureAwait(false);

                if (token.IsCancellationRequested)
                    return;

                // 5. Paste the exact Unicode / special-character query via Ctrl+V
                SendCtrlV();

                // Wait briefly for the web app's input listener to register the text and enable submit
                await Task.Delay(320, token).ConfigureAwait(false);

                if (token.IsCancellationRequested)
                    return;

                if (!WindowMatchesHints(GetForegroundWindow(), windowTitleHints))
                    return;

                // 6. Submit strictly ONCE
                SendEnter();
            }
            catch (OperationCanceledException)
            {
                // A newer search superseded this one; exit cleanly
            }
            catch
            {
                // Graceful fallback: query remains in clipboard so the user can still paste manually
            }
        }

        private static AutomationElement FindPromptInputElement(IntPtr browserHwnd, string[] inputNameHints)
        {
            try
            {
                AutomationElement root = AutomationElement.FromHandle(browserHwnd);
                if (root == null)
                    return null;

                // Find editable controls inside the page
                var editCondition = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));

                AutomationElementCollection candidates = root.FindAll(TreeScope.Descendants, editCondition);
                if (candidates == null || candidates.Count == 0)
                    return null;

                AutomationElement bestHintMatch = null;
                AutomationElement bestFallbackEdit = null;
                double bestFallbackY = -1;

                for (int i = 0; i < candidates.Count; i++)
                {
                    AutomationElement el;
                    try { el = candidates[i]; } catch { continue; }
                    if (el == null) continue;

                    try
                    {
                        if (!el.Current.IsEnabled || el.Current.IsOffscreen || !el.Current.IsKeyboardFocusable)
                            continue;

                        Rect bounds = el.Current.BoundingRectangle;
                        if (bounds.IsEmpty || bounds.Width < 80 || bounds.Height < 16)
                            continue;

                        string name = el.Current.Name ?? string.Empty;
                        if (IsBrowserChromeInput(name))
                            continue;

                        // Priority 1: Exact platform prompt input name match (e.g. "Enter a prompt", "Message DeepSeek")
                        for (int h = 0; h < inputNameHints.Length; h++)
                        {
                            if (name.IndexOf(inputNameHints[h], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                bestHintMatch = el;
                                break;
                            }
                        }

                        if (bestHintMatch != null)
                            return bestHintMatch;

                        // Priority 2: Bottom-most visible Edit control inside web content (below top 130px browser toolbar)
                        if (el.Current.ControlType == ControlType.Edit && bounds.Top > 130 && bounds.Top > bestFallbackY)
                        {
                            bestFallbackY = bounds.Top;
                            bestFallbackEdit = el;
                        }
                    }
                    catch
                    {
                        // Element may have detached during SPA render; skip safely
                    }
                }

                return bestFallbackEdit;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsBrowserChromeInput(string accessibleName)
        {
            if (string.IsNullOrEmpty(accessibleName))
                return false;

            for (int i = 0; i < BrowserAddressBarHints.Length; i++)
            {
                if (accessibleName.IndexOf(BrowserAddressBarHints[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static void TryFocusPromptElement(AutomationElement promptElement)
        {
            try { promptElement.SetFocus(); } catch { }

            try
            {
                Rect rect = promptElement.Current.BoundingRectangle;
                if (!rect.IsEmpty && rect.Width > 4 && rect.Height > 4)
                {
                    int clickX = (int)(rect.Left + Math.Min(rect.Width / 2.0, 80.0));
                    int clickY = (int)(rect.Top + rect.Height / 2.0);
                    ClickAtScreenPoint(clickX, clickY);
                }
            }
            catch { }
        }

        private static void EnsureClipboardTextOnSta(string text)
        {
            if (Application.Current != null && Application.Current.Dispatcher != null)
            {
                try
                {
                    Application.Current.Dispatcher.Invoke(() => TrySetClipboardText(text));
                    return;
                }
                catch { }
            }

            var staThread = new Thread(() => TrySetClipboardText(text));
            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            staThread.Join(1000);
        }

        private static void TrySetClipboardText(string text)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
            }
            catch
            {
                // Clipboard may occasionally be locked by another process; non-fatal
            }
        }

        private static string ReplaceCaseInsensitive(string input, string search, string replacement)
        {
            int idx = input.IndexOf(search, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return input;

            return input.Substring(0, idx) + replacement + input.Substring(idx + search.Length);
        }

        #region Win32 Helpers for Window Discovery, Focus & Input

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        private const int SW_RESTORE = 9;
        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_V = 0x56;
        private const ushort VK_RETURN = 0x0D;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private static IntPtr FindVisibleWindowByTitleHints(string[] hints)
        {
            IntPtr found = IntPtr.Zero;
            var sb = new StringBuilder(256);

            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd))
                    return true;

                sb.Clear();
                if (GetWindowText(hWnd, sb, sb.Capacity) > 0)
                {
                    string title = sb.ToString();
                    for (int i = 0; i < hints.Length; i++)
                    {
                        if (title.IndexOf(hints[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            found = hWnd;
                            return false;
                        }
                    }
                }
                return true;
            }, IntPtr.Zero);

            return found;
        }

        private static bool WindowMatchesHints(IntPtr hWnd, string[] hints)
        {
            if (hWnd == IntPtr.Zero)
                return false;

            var sb = new StringBuilder(256);
            if (GetWindowText(hWnd, sb, sb.Capacity) <= 0)
                return false;

            string title = sb.ToString();
            for (int i = 0; i < hints.Length; i++)
            {
                if (title.IndexOf(hints[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static void FocusWindowCleanly(IntPtr hWnd)
        {
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            uint curThread = GetCurrentThreadId();
            bool attached = false;

            try
            {
                if (fgThread != 0 && fgThread != curThread)
                    attached = AttachThreadInput(fgThread, curThread, true);

                BringWindowToTop(hWnd);
                if (IsIconic(hWnd))
                    ShowWindow(hWnd, SW_RESTORE);
                SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attached)
                    AttachThreadInput(fgThread, curThread, false);
            }
        }

        private static void ClickAtScreenPoint(int x, int y)
        {
            SetCursorPos(x, y);
            var inputs = new INPUT[2];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].U.mi.dwFlags = MOUSEEVENTF_LEFTDOWN;
            inputs[1].type = INPUT_MOUSE;
            inputs[1].U.mi.dwFlags = MOUSEEVENTF_LEFTUP;
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendCtrlV()
        {
            var inputs = new INPUT[4];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = VK_CONTROL;

            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].U.ki.wVk = VK_V;

            inputs[2].type = INPUT_KEYBOARD;
            inputs[2].U.ki.wVk = VK_V;
            inputs[2].U.ki.dwFlags = KEYEVENTF_KEYUP;

            inputs[3].type = INPUT_KEYBOARD;
            inputs[3].U.ki.wVk = VK_CONTROL;
            inputs[3].U.ki.dwFlags = KEYEVENTF_KEYUP;

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendEnter()
        {
            var inputs = new INPUT[2];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = VK_RETURN;

            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].U.ki.wVk = VK_RETURN;
            inputs[1].U.ki.dwFlags = KEYEVENTF_KEYUP;

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        #endregion
    }
}
