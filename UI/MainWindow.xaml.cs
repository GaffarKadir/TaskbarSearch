using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace TaskbarSearch
{
    public partial class MainWindow : Window
    {
        private readonly WebsiteStore _websiteStore = new WebsiteStore();
        private readonly SearchService _searchService = new SearchService();
        private List<WebsiteEntry> _websites = new List<WebsiteEntry>();
        private int _currentEngineIndex = 0;
        private int _switchGeneration = 0;
        private bool _isClosingPopup = false;
        private bool _isManageMode = false;
        private WebsiteEntry _pendingDeleteSite = null;

        private readonly List<Button> _popupOptionButtons = new List<Button>();
        private readonly TaskbarHost _taskbarHost = new TaskbarHost();
        private IntPtr _hwnd = IntPtr.Zero;
        private DispatcherTimer _taskbarSyncTimer;
        private DispatcherTimer _statusResetTimer;

        public MainWindow()
        {
            InitializeComponent();

            _websites = _websiteStore.Load();
            ApplySystemTheme();
            RebuildAllWebsiteLists();
            ApplyActiveEngineVisual(false);

            this.IsVisibleChanged += MainWindow_IsVisibleChanged;
            this.Activated += MainWindow_Activated;
            this.Deactivated += MainWindow_Deactivated;

            _taskbarSyncTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(750)
            };
            _taskbarSyncTimer.Tick += (s, e) => SyncWithTaskbar(false);

            _statusResetTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(3.5)
            };
            _statusResetTimer.Tick += (s, e) =>
            {
                _statusResetTimer.Stop();
                if (CurrentEngine != null)
                    SearchBox.Tag = CurrentEngine.Placeholder;
            };
        }

        private WebsiteEntry CurrentEngine =>
            (_websites != null && _websites.Count > 0 && _currentEngineIndex >= 0 && _currentEngineIndex < _websites.Count)
                ? _websites[_currentEngineIndex]
                : null;

        private void ApplySystemTheme()
        {
            bool useLightTheme = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val is int intVal)
                            useLightTheme = intVal == 1;
                    }
                }
            }
            catch { }

            if (useLightTheme)
            {
                Resources["BarBgStartColor"] = Color.FromRgb(248, 248, 250);
                Resources["BarBgEndColor"] = Color.FromRgb(234, 234, 240);
                Resources["BarBorderBrush"] = new SolidColorBrush(Color.FromRgb(206, 206, 214));
                Resources["BarForegroundBrush"] = new SolidColorBrush(Color.FromRgb(28, 28, 32));
                Resources["BarPlaceholderBrush"] = new SolidColorBrush(Color.FromRgb(110, 110, 120));
                Resources["PopupBgBrush"] = new SolidColorBrush(Color.FromRgb(252, 252, 254));
                Resources["PopupBorderBrush"] = new SolidColorBrush(Color.FromRgb(214, 214, 222));
                Resources["PopupHeaderBrush"] = new SolidColorBrush(Color.FromRgb(112, 112, 124));
                Resources["PopupDividerBrush"] = new SolidColorBrush(Color.FromRgb(228, 228, 234));
                Resources["ItemHoverBrush"] = new SolidColorBrush(Color.FromRgb(238, 239, 245));
                Resources["ItemSelectedBrush"] = new SolidColorBrush(Color.FromRgb(232, 237, 252));
                Resources["ItemSubtextBrush"] = new SolidColorBrush(Color.FromRgb(105, 105, 118));
                Resources["InputBgBrush"] = new SolidColorBrush(Color.FromRgb(255, 255, 255));
                Resources["InputBorderBrush"] = new SolidColorBrush(Color.FromRgb(204, 206, 216));
                Resources["DangerBgBrush"] = new SolidColorBrush(Color.FromRgb(253, 236, 238));
                Resources["DangerBorderBrush"] = new SolidColorBrush(Color.FromRgb(235, 166, 174));
                Resources["DangerTextBrush"] = new SolidColorBrush(Color.FromRgb(196, 43, 57));
            }
            else
            {
                Resources["BarBgStartColor"] = Color.FromRgb(44, 44, 44);
                Resources["BarBgEndColor"] = Color.FromRgb(22, 22, 22);
                Resources["BarBorderBrush"] = new SolidColorBrush(Color.FromRgb(58, 58, 58));
                Resources["BarForegroundBrush"] = new SolidColorBrush(Color.FromRgb(238, 238, 238));
                Resources["BarPlaceholderBrush"] = new SolidColorBrush(Color.FromRgb(160, 160, 160));
                Resources["PopupBgBrush"] = new SolidColorBrush(Color.FromRgb(28, 28, 32));
                Resources["PopupBorderBrush"] = new SolidColorBrush(Color.FromRgb(52, 52, 59));
                Resources["PopupHeaderBrush"] = new SolidColorBrush(Color.FromRgb(142, 142, 152));
                Resources["PopupDividerBrush"] = new SolidColorBrush(Color.FromRgb(44, 44, 51));
                Resources["ItemHoverBrush"] = new SolidColorBrush(Color.FromRgb(42, 42, 49));
                Resources["ItemSelectedBrush"] = new SolidColorBrush(Color.FromRgb(47, 49, 61));
                Resources["ItemSubtextBrush"] = new SolidColorBrush(Color.FromRgb(140, 140, 150));
                Resources["InputBgBrush"] = new SolidColorBrush(Color.FromRgb(37, 37, 43));
                Resources["InputBorderBrush"] = new SolidColorBrush(Color.FromRgb(61, 61, 70));
                Resources["DangerBgBrush"] = new SolidColorBrush(Color.FromRgb(54, 30, 34));
                Resources["DangerBorderBrush"] = new SolidColorBrush(Color.FromRgb(122, 45, 53));
                Resources["DangerTextBrush"] = new SolidColorBrush(Color.FromRgb(242, 107, 116));
            }
        }

        private Color ParseAccentColor(string hex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex))
                    return (Color)ColorConverter.ConvertFromString(hex);
            }
            catch { }

            return Color.FromRgb(77, 107, 254);
        }

        private Brush ParseAccentBrush(string hex)
        {
            return new SolidColorBrush(ParseAccentColor(hex));
        }

        private static bool IsReducedMotionEnabled()
        {
            return !SystemParameters.ClientAreaAnimation;
        }

        /// <summary>
        /// Creates either a built-in vector brand logo or a favicon + clean letter-badge fallback for custom websites.
        /// </summary>
        private FrameworkElement CreateWebsiteLogo(WebsiteEntry entry, double size)
        {
            if (entry == null)
            {
                var globe = (FrameworkElement)FindResource("LogoGlobe");
                globe.Width = size;
                globe.Height = size;
                return globe;
            }

            if (!string.IsNullOrEmpty(entry.BuiltInLogoKey))
            {
                object res = TryFindResource(entry.BuiltInLogoKey);
                if (res is FrameworkElement builtIn)
                {
                    builtIn.Width = size;
                    builtIn.Height = size;
                    return builtIn;
                }
            }

            // Custom website: show crisp letter badge immediately and overlay auto-detected favicon when loaded
            var hostGrid = new Grid
            {
                Width = size,
                Height = size
            };

            string initial = !string.IsNullOrWhiteSpace(entry.DisplayName)
                ? entry.DisplayName.Trim().Substring(0, 1).ToUpperInvariant()
                : "W";

            var fallbackBadge = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.28),
                Background = ParseAccentBrush(entry.AccentHex),
                Child = new TextBlock
                {
                    Text = initial,
                    Foreground = Brushes.White,
                    FontSize = Math.Max(9, size * 0.56),
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            hostGrid.Children.Add(fallbackBadge);

            if (!string.IsNullOrWhiteSpace(entry.FaviconUrl) && Uri.TryCreate(entry.FaviconUrl, UriKind.Absolute, out Uri favUri))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = favUri;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();

                    var img = new Image
                    {
                        Source = bmp,
                        Width = size,
                        Height = size,
                        Stretch = Stretch.Uniform,
                        Visibility = Visibility.Collapsed
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                    bmp.DownloadCompleted += (s, e) =>
                    {
                        img.Visibility = Visibility.Visible;
                        fallbackBadge.Visibility = Visibility.Collapsed;
                    };
                    bmp.DownloadFailed += (s, e) =>
                    {
                        img.Visibility = Visibility.Collapsed;
                        fallbackBadge.Visibility = Visibility.Visible;
                    };

                    if (!bmp.IsDownloading && bmp.PixelWidth > 0)
                    {
                        img.Visibility = Visibility.Visible;
                        fallbackBadge.Visibility = Visibility.Collapsed;
                    }

                    hostGrid.Children.Add(img);
                }
                catch
                {
                    // Fallback letter badge remains visible
                }
            }

            return hostGrid;
        }

        private void RebuildAllWebsiteLists()
        {
            if (_currentEngineIndex >= _websites.Count)
                _currentEngineIndex = Math.Max(0, _websites.Count - 1);

            BuildToolPickerItems();
            BuildManageItems();
        }

        private void BuildToolPickerItems()
        {
            ToolListPanel.Children.Clear();
            _popupOptionButtons.Clear();

            EmptySelectionText.Visibility = _websites.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            OpenWebsiteButton.Visibility = _websites.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            var buttonStyle = (Style)FindResource("ToolOptionButtonStyle");

            for (int i = 0; i < _websites.Count; i++)
            {
                int index = i;
                WebsiteEntry info = _websites[i];

                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement logo = CreateWebsiteLogo(info, 18);
                logo.HorizontalAlignment = HorizontalAlignment.Left;
                logo.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(logo, 0);
                rowGrid.Children.Add(logo);

                var textPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var nameBlock = new TextBlock
                {
                    Text = info.DisplayName,
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center
                };
                nameBlock.SetResourceReference(TextBlock.ForegroundProperty, "BarForegroundBrush");
                textPanel.Children.Add(nameBlock);

                if (!string.IsNullOrWhiteSpace(info.Category))
                {
                    var categoryBlock = new TextBlock
                    {
                        Text = info.Category,
                        FontSize = 11,
                        Margin = new Thickness(7, 1, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Opacity = 0.75
                    };
                    categoryBlock.SetResourceReference(TextBlock.ForegroundProperty, "ItemSubtextBrush");
                    textPanel.Children.Add(categoryBlock);
                }

                Grid.SetColumn(textPanel, 1);
                rowGrid.Children.Add(textPanel);

                var checkBadge = new TextBlock
                {
                    Text = "✓",
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(8, 0, 2, 0),
                    Foreground = ParseAccentBrush(info.AccentHex),
                    Visibility = Visibility.Collapsed
                };
                Grid.SetColumn(checkBadge, 2);
                rowGrid.Children.Add(checkBadge);

                var btn = new Button
                {
                    Style = buttonStyle,
                    Content = rowGrid,
                    Tag = checkBadge
                };

                btn.Click += (s, e) => OnPopupToolSelected(index);
                ToolListPanel.Children.Add(btn);
                _popupOptionButtons.Add(btn);
            }

            UpdatePopupSelectionVisuals();
        }

        private void BuildManageItems()
        {
            ManageListPanel.Children.Clear();
            var removeStyle = (Style)FindResource("RemoveIconButtonStyle");

            if (_websites.Count == 0)
            {
                var emptyNote = new TextBlock
                {
                    Text = "Your list is empty. Click \"+ Add Website\" below.",
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(8, 10, 8, 10)
                };
                emptyNote.SetResourceReference(TextBlock.ForegroundProperty, "ItemSubtextBrush");
                ManageListPanel.Children.Add(emptyNote);
                return;
            }

            for (int i = 0; i < _websites.Count; i++)
            {
                WebsiteEntry site = _websites[i];

                var rowBorder = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 6, 6, 6),
                    Margin = new Thickness(0, 1.5, 0, 1.5),
                    Background = Brushes.Transparent
                };

                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement logo = CreateWebsiteLogo(site, 17);
                logo.HorizontalAlignment = HorizontalAlignment.Left;
                logo.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(logo, 0);
                rowGrid.Children.Add(logo);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameBlock = new TextBlock
                {
                    Text = site.DisplayName,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameBlock.SetResourceReference(TextBlock.ForegroundProperty, "BarForegroundBrush");
                infoStack.Children.Add(nameBlock);

                var hostBlock = new TextBlock
                {
                    Text = site.DisplayHost,
                    FontSize = 10.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Opacity = 0.8
                };
                hostBlock.SetResourceReference(TextBlock.ForegroundProperty, "ItemSubtextBrush");
                infoStack.Children.Add(hostBlock);

                Grid.SetColumn(infoStack, 1);
                rowGrid.Children.Add(infoStack);

                var removeBtn = new Button
                {
                    Style = removeStyle,
                    Content = new TextBlock { Text = "×", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, -1, 0, 0) },
                    ToolTip = $"Remove {site.DisplayName}",
                    VerticalAlignment = VerticalAlignment.Center
                };
                removeBtn.Click += (s, e) => PromptDeleteWebsite(site);
                Grid.SetColumn(removeBtn, 2);
                rowGrid.Children.Add(removeBtn);

                rowBorder.Child = rowGrid;
                rowBorder.MouseEnter += (s, e) => rowBorder.SetResourceReference(Border.BackgroundProperty, "ItemHoverBrush");
                rowBorder.MouseLeave += (s, e) => rowBorder.Background = Brushes.Transparent;

                ManageListPanel.Children.Add(rowBorder);
            }
        }

        private void ApplyActiveEngineVisual(bool animate)
        {
            WebsiteEntry active = CurrentEngine;
            object previousLogo = ActiveLogoHost.Content;

            if (active != null)
            {
                SearchBox.Tag = active.Placeholder;
                ToolSelectorButton.ToolTip = $"{active.DisplayName} — click to choose or manage websites";
            }
            else
            {
                SearchBox.Tag = "Click left icon to add a website...";
                ToolSelectorButton.ToolTip = "No websites configured — click to add";
            }

            UpdatePopupSelectionVisuals();

            bool reduceMotion = IsReducedMotionEnabled();
            if (!animate || reduceMotion || previousLogo == null)
            {
                OutgoingLogoHost.Visibility = Visibility.Collapsed;
                OutgoingLogoHost.Content = null;
                ActiveLogoHost.Content = CreateWebsiteLogo(active, 19);
                ActiveLogoHost.Opacity = 1.0;
                ActiveLogoScale.ScaleX = 1.0;
                ActiveLogoScale.ScaleY = 1.0;
                ActiveLogoTranslate.Y = 0;
                ActiveLogoGlow.Opacity = 0;
                return;
            }

            int gen = ++_switchGeneration;
            Color accent = ParseAccentColor(active?.AccentHex);
            var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
            var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var easeInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

            // 1. Smoothly exit the outgoing website logo (fade + zoom-out + slide up)
            OutgoingLogoHost.BeginAnimation(UIElement.OpacityProperty, null);
            OutgoingLogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            OutgoingLogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            OutgoingLogoTranslate.BeginAnimation(TranslateTransform.YProperty, null);

            OutgoingLogoHost.Content = previousLogo;
            OutgoingLogoHost.Opacity = 1.0;
            OutgoingLogoHost.Visibility = Visibility.Visible;
            OutgoingLogoScale.ScaleX = 1.0;
            OutgoingLogoScale.ScaleY = 1.0;
            OutgoingLogoTranslate.Y = 0;

            var exitDuration = TimeSpan.FromMilliseconds(120);
            var outFade = new DoubleAnimation(1.0, 0.0, exitDuration) { EasingFunction = easeIn };
            outFade.Completed += (s, e) =>
            {
                if (gen == _switchGeneration)
                {
                    OutgoingLogoHost.Visibility = Visibility.Collapsed;
                    OutgoingLogoHost.Content = null;
                }
            };
            OutgoingLogoHost.BeginAnimation(UIElement.OpacityProperty, outFade);
            OutgoingLogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.72, exitDuration) { EasingFunction = easeIn });
            OutgoingLogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.72, exitDuration) { EasingFunction = easeIn });
            OutgoingLogoTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -10, exitDuration) { EasingFunction = easeIn });

            // 2. Stylish entrance for the newly selected website logo (delayed slightly for clean handoff)
            ActiveLogoHost.BeginAnimation(UIElement.OpacityProperty, null);
            ActiveLogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ActiveLogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ActiveLogoTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            ActiveLogoGlow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, null);

            ActiveLogoHost.Content = CreateWebsiteLogo(active, 19);
            ActiveLogoHost.Opacity = 0.0;
            ActiveLogoScale.ScaleX = 0.68;
            ActiveLogoScale.ScaleY = 0.68;
            ActiveLogoTranslate.Y = 11;
            ActiveLogoGlow.Color = accent;
            ActiveLogoGlow.Opacity = 0.0;

            var enterDelay = TimeSpan.FromMilliseconds(65);
            var enterDuration = TimeSpan.FromMilliseconds(220);

            ActiveLogoHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, enterDuration) { BeginTime = enterDelay, EasingFunction = easeOut });
            ActiveLogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.68, 1.0, enterDuration) { BeginTime = enterDelay, EasingFunction = easeOut });
            ActiveLogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.68, 1.0, enterDuration) { BeginTime = enterDelay, EasingFunction = easeOut });
            ActiveLogoTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(11, 0, enterDuration) { BeginTime = enterDelay, EasingFunction = easeOut });

            var logoGlowPulse = new DoubleAnimationUsingKeyFrames { BeginTime = enterDelay };
            logoGlowPulse.KeyFrames.Add(new EasingDoubleKeyFrame(0.75, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95)), easeOut));
            logoGlowPulse.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270)), easeIn));
            ActiveLogoGlow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, logoGlowPulse);

            // 3. Subtle SearchBox placeholder slide + fade entrance
            SearchBox.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(210)) { BeginTime = TimeSpan.FromMilliseconds(45), EasingFunction = easeOut });
            SearchBoxTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210)) { BeginTime = TimeSpan.FromMilliseconds(45), EasingFunction = easeOut });

            // 4. Subtle accent light sweep & border glow pulse across the pill bar
            SwitchGlowBrush.GradientStops[0].Color = Color.FromArgb(0, accent.R, accent.G, accent.B);
            SwitchGlowMidStop.Color = Color.FromArgb(72, accent.R, accent.G, accent.B);
            SwitchGlowBrush.GradientStops[2].Color = Color.FromArgb(0, accent.R, accent.G, accent.B);

            var sweepWidth = Math.Max(260, MainBorder.ActualWidth) + 120;
            SwitchGlowTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-110, sweepWidth, TimeSpan.FromMilliseconds(310)) { EasingFunction = easeInOut });

            var sweepOpacity = new DoubleAnimationUsingKeyFrames();
            sweepOpacity.KeyFrames.Add(new EasingDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)), easeOut));
            sweepOpacity.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310)), easeIn));
            SwitchGlowSweep.BeginAnimation(UIElement.OpacityProperty, sweepOpacity);

            SwitchBorderRing.BorderBrush = new SolidColorBrush(accent);
            var borderPulse = new DoubleAnimationUsingKeyFrames();
            borderPulse.KeyFrames.Add(new EasingDoubleKeyFrame(0.62, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100)), easeOut));
            borderPulse.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320)), easeIn));
            SwitchBorderRing.BeginAnimation(UIElement.OpacityProperty, borderPulse);
        }

        private void UpdatePopupSelectionVisuals()
        {
            for (int i = 0; i < _popupOptionButtons.Count && i < _websites.Count; i++)
            {
                Button btn = _popupOptionButtons[i];
                bool isSelected = i == _currentEngineIndex;
                var checkBadge = btn.Tag as TextBlock;

                if (isSelected)
                {
                    btn.SetResourceReference(Button.BackgroundProperty, "ItemSelectedBrush");
                    btn.BorderBrush = ParseAccentBrush(_websites[i].AccentHex);
                    if (checkBadge != null)
                        checkBadge.Visibility = Visibility.Visible;
                }
                else
                {
                    btn.Background = Brushes.Transparent;
                    btn.BorderBrush = Brushes.Transparent;
                    if (checkBadge != null)
                        checkBadge.Visibility = Visibility.Collapsed;
                }
            }

            if (CurrentEngine != null)
                OpenWebsiteLabel.Text = $"Open {CurrentEngine.DisplayName} website";
        }

        private void SetManageMode(bool manage, bool animate)
        {
            _isManageMode = manage;
            _pendingDeleteSite = null;
            DeleteConfirmBanner.Visibility = Visibility.Collapsed;
            AddWebsitePanel.Visibility = Visibility.Collapsed;
            AddSiteErrorText.Visibility = Visibility.Collapsed;
            ManageFooterRow.Visibility = Visibility.Visible;

            if (manage)
            {
                PopupHeaderTitle.Text = "MANAGE WEBSITES";
                ManageToggleText.Text = "Done";
                ManageGearIcon.Visibility = Visibility.Collapsed;
                SelectionViewPanel.Visibility = Visibility.Collapsed;
                ManageViewPanel.Visibility = Visibility.Visible;
                BuildManageItems();

                if (animate)
                {
                    ManageViewPanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                }
            }
            else
            {
                PopupHeaderTitle.Text = "SEARCH & AI TOOLS";
                ManageToggleText.Text = "Manage";
                ManageGearIcon.Visibility = Visibility.Visible;
                ManageViewPanel.Visibility = Visibility.Collapsed;
                SelectionViewPanel.Visibility = Visibility.Visible;
                BuildToolPickerItems();

                if (animate)
                {
                    SelectionViewPanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                }
            }
        }

        private void ManageToggleButton_Click(object sender, RoutedEventArgs e)
        {
            SetManageMode(!_isManageMode, true);
        }

        private void PromptDeleteWebsite(WebsiteEntry site)
        {
            _pendingDeleteSite = site;
            DeleteConfirmText.Text = $"Remove \"{site.DisplayName}\"?";
            DeleteConfirmBanner.Visibility = Visibility.Visible;
            DeleteConfirmBanner.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }

        private void CancelDeleteButton_Click(object sender, RoutedEventArgs e)
        {
            _pendingDeleteSite = null;
            DeleteConfirmBanner.Visibility = Visibility.Collapsed;
        }

        private void ConfirmDeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingDeleteSite == null)
                return;

            string activeId = CurrentEngine?.Id;
            _websites.Remove(_pendingDeleteSite);
            _pendingDeleteSite = null;
            DeleteConfirmBanner.Visibility = Visibility.Collapsed;

            // Preserve active selection if possible
            int restoredIndex = -1;
            if (!string.IsNullOrEmpty(activeId))
            {
                for (int i = 0; i < _websites.Count; i++)
                {
                    if (_websites[i].Id == activeId)
                    {
                        restoredIndex = i;
                        break;
                    }
                }
            }

            _currentEngineIndex = restoredIndex >= 0 ? restoredIndex : 0;
            _websiteStore.Save(_websites);
            RebuildAllWebsiteLists();
            ApplyActiveEngineVisual(true);
        }

        private void ShowAddFormButton_Click(object sender, RoutedEventArgs e)
        {
            _pendingDeleteSite = null;
            DeleteConfirmBanner.Visibility = Visibility.Collapsed;
            NewSiteNameBox.Text = string.Empty;
            NewSiteUrlBox.Text = string.Empty;
            AddSiteErrorText.Visibility = Visibility.Collapsed;
            ManageFooterRow.Visibility = Visibility.Collapsed;
            AddWebsitePanel.Visibility = Visibility.Visible;
            AddWebsitePanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            NewSiteNameBox.Focus();
            Keyboard.Focus(NewSiteNameBox);
        }

        private void CancelAddWebsite_Click(object sender, RoutedEventArgs e)
        {
            AddWebsitePanel.Visibility = Visibility.Collapsed;
            AddSiteErrorText.Visibility = Visibility.Collapsed;
            ManageFooterRow.Visibility = Visibility.Visible;
        }

        private void AddWebsiteInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                TryAddWebsite();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelAddWebsite_Click(sender, e);
                e.Handled = true;
            }
        }

        private void ConfirmAddWebsite_Click(object sender, RoutedEventArgs e)
        {
            TryAddWebsite();
        }

        private void TryAddWebsite()
        {
            string name = (NewSiteNameBox.Text ?? string.Empty).Trim();
            string rawUrl = (NewSiteUrlBox.Text ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                ShowAddError("Please enter a website name.");
                NewSiteNameBox.Focus();
                return;
            }

            if (!WebsiteStore.ValidateAndNormalizeUrl(rawUrl, out string normalizedUrl, out string host, out string urlError))
            {
                ShowAddError(urlError);
                NewSiteUrlBox.Focus();
                return;
            }

            if (WebsiteStore.IsDuplicate(_websites, name, normalizedUrl, out string dupError))
            {
                ShowAddError(dupError);
                return;
            }

            WebsiteEntry entry = WebsiteStore.CreateCustomEntry(name, normalizedUrl, host);
            _websites.Add(entry);
            _currentEngineIndex = _websites.Count - 1;
            _websiteStore.Save(_websites);

            AddWebsitePanel.Visibility = Visibility.Collapsed;
            AddSiteErrorText.Visibility = Visibility.Collapsed;
            ManageFooterRow.Visibility = Visibility.Visible;

            RebuildAllWebsiteLists();
            ApplyActiveEngineVisual(true);
        }

        private void ShowAddError(string message)
        {
            AddSiteErrorText.Text = message;
            AddSiteErrorText.Visibility = Visibility.Visible;
        }

        private void ResetDefaultsButton_Click(object sender, RoutedEventArgs e)
        {
            _websites = _websiteStore.GetDefaultWebsites();
            _currentEngineIndex = 0;
            _pendingDeleteSite = null;
            DeleteConfirmBanner.Visibility = Visibility.Collapsed;
            _websiteStore.Save(_websites);
            RebuildAllWebsiteLists();
            ApplyActiveEngineVisual(true);
        }

        private void AnimateChevron(bool isOpen)
        {
            ChevronRotate.BeginAnimation(
                RotateTransform.AngleProperty,
                new DoubleAnimation(isOpen ? 180 : 0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private void OpenToolPicker()
        {
            if (ToolPickerPopup.IsOpen && !_isClosingPopup)
            {
                CloseToolPicker(false);
                return;
            }

            _isClosingPopup = false;
            SetManageMode(false, false);

            ToolPickerCard.BeginAnimation(UIElement.OpacityProperty, null);
            PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            PopupTranslate.BeginAnimation(TranslateTransform.YProperty, null);

            ToolPickerCard.Opacity = 0;
            PopupScale.ScaleX = 0.94;
            PopupScale.ScaleY = 0.94;
            PopupTranslate.Y = 10;

            ToolPickerPopup.IsOpen = true;
            AnimateChevron(true);

            var duration = TimeSpan.FromMilliseconds(180);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            ToolPickerCard.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, duration) { EasingFunction = ease });
            PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, duration) { EasingFunction = ease });
            PopupTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration) { EasingFunction = ease });
        }

        private void CloseToolPicker(bool focusSearchAfter)
        {
            if (!ToolPickerPopup.IsOpen || _isClosingPopup)
                return;

            _isClosingPopup = true;
            AnimateChevron(false);

            var duration = TimeSpan.FromMilliseconds(130);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };

            var fadeOut = new DoubleAnimation(ToolPickerCard.Opacity, 0, duration) { EasingFunction = ease };
            fadeOut.Completed += (s, e) =>
            {
                ToolPickerPopup.IsOpen = false;
                _isClosingPopup = false;
                if (focusSearchAfter)
                    FocusSearchInput();
            };

            ToolPickerCard.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.96, duration) { EasingFunction = ease });
            PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.96, duration) { EasingFunction = ease });
            PopupTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 8, duration) { EasingFunction = ease });
        }

        private void ToolPickerPopup_Closed(object sender, EventArgs e)
        {
            _isClosingPopup = false;
            _pendingDeleteSite = null;
            AnimateChevron(false);
        }

        private void OnPopupToolSelected(int index)
        {
            if (index >= 0 && index < _websites.Count)
            {
                bool changed = index != _currentEngineIndex;
                _currentEngineIndex = index;
                ApplyActiveEngineVisual(changed);
            }
            CloseToolPicker(true);
        }

        private void ToolSelectorButton_Click(object sender, RoutedEventArgs e)
        {
            OpenToolPicker();
        }

        private void SearchSubmitButton_Click(object sender, RoutedEventArgs e)
        {
            SubmitCurrentQuery();
        }

        private void OpenWebsiteButton_Click(object sender, RoutedEventArgs e)
        {
            if (CurrentEngine == null)
                return;

            CloseToolPicker(false);
            OpenUrl(CurrentEngine.HomepageUrl);
        }

        private void MainWindow_Activated(object sender, EventArgs e)
        {
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal; } catch { }
        }

        private void MainWindow_Deactivated(object sender, EventArgs e)
        {
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Idle; } catch { }
            TrimMemory();
        }

        private void MainWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            bool isVisible = (bool)e.NewValue;
            if (isVisible)
            {
                SyncWithTaskbar(true);
                _taskbarSyncTimer.Start();
            }
            else
            {
                ToolPickerPopup.IsOpen = false;
                _taskbarSyncTimer.Stop();
                TrimMemory();
            }
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, UIntPtr minimumWorkingSetSize, UIntPtr maximumWorkingSetSize);

        internal static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (UIntPtr)unchecked((ulong)-1), (UIntPtr)unchecked((ulong)-1));
                }
            }
            catch { }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;

            HwndSource source = HwndSource.FromHwnd(_hwnd);
            if (source != null)
            {
                source.AddHook(WndProc);
            }

            _taskbarHost.Attach(_hwnd);
            SyncWithTaskbar(true);
        }

        protected override void OnClosed(EventArgs e)
        {
            _taskbarSyncTimer.Stop();
            _statusResetTimer.Stop();
            SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            base.OnClosed(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == TaskbarHost.WM_MOUSEACTIVATE)
            {
                FocusSearchInput();
                handled = true;
                return new IntPtr(TaskbarHost.MA_ACTIVATE);
            }

            if (_taskbarHost.TaskbarCreatedMessage != 0 && msg == (int)_taskbarHost.TaskbarCreatedMessage)
            {
                Dispatcher.BeginInvoke(new Action(() => SyncWithTaskbar(true)), DispatcherPriority.Background);
            }
            else if (msg == TaskbarHost.WM_DPICHANGED)
            {
                Dispatcher.BeginInvoke(new Action(() => SyncWithTaskbar(true)), DispatcherPriority.Background);
            }

            return IntPtr.Zero;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
            SyncWithTaskbar(true);
            _taskbarSyncTimer.Start();

            await System.Threading.Tasks.Task.Delay(1500);
            TrimMemory();
        }

        private void SystemEvents_DisplaySettingsChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() => SyncWithTaskbar(true)), DispatcherPriority.Background);
        }

        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color)
            {
                Dispatcher.BeginInvoke(new Action(ApplySystemTheme), DispatcherPriority.Background);
            }
        }

        internal void SyncWithTaskbar(bool force)
        {
            if (_hwnd == IntPtr.Zero || !this.IsVisible)
                return;

            double dpiScaleX = 1.0;
            double dpiScaleY = 1.0;
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                Matrix m = source.CompositionTarget.TransformToDevice;
                dpiScaleX = m.M11;
                dpiScaleY = m.M22;
            }

            if (_taskbarHost.UpdatePosition(_hwnd, dpiScaleX, dpiScaleY, force, out double widthDip, out double heightDip))
            {
                if (widthDip > 0 && Math.Abs(this.Width - widthDip) > 0.5)
                    this.Width = widthDip;

                if (heightDip > 0 && Math.Abs(this.Height - heightDip) > 0.5)
                    this.Height = heightDip;
            }
        }

        internal void FocusSearchInput()
        {
            if (_hwnd != IntPtr.Zero)
            {
                _taskbarHost.FocusEmbeddedWindow(_hwnd);
            }
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
        }

        private void SearchArea_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Right)
            {
                OpenToolPicker();
                e.Handled = true;
                return;
            }

            FocusSearchInput();
        }

        private void MainBorder_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (MainBorder.ActualHeight > 0)
            {
                MainBorder.CornerRadius = new CornerRadius(MainBorder.ActualHeight / 2.0);
            }
        }

        private void SubmitCurrentQuery()
        {
            if (CurrentEngine == null)
            {
                OpenToolPicker();
                SetManageMode(true, true);
                return;
            }

            string query = SearchBox.Text.Trim();
            PerformSearch(query);
            if (!string.IsNullOrEmpty(query))
            {
                SearchBox.Text = string.Empty;
            }
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && ToolPickerPopup.IsOpen)
            {
                CloseToolPicker(true);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter)
            {
                SubmitCurrentQuery();
            }
        }

        private void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not open URL. Error: {ex.Message}", "Search Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ShowTemporaryStatus(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            _statusResetTimer.Stop();
            SearchBox.Tag = message;
            _statusResetTimer.Start();
        }

        private void PerformSearch(string query)
        {
            WebsiteEntry engine = CurrentEngine;
            if (engine == null)
                return;

            SearchExecutionResult result = _searchService.Execute(engine, query);
            if (!result.Success)
            {
                MessageBox.Show($"Could not open search. Error: {result.ErrorMessage}", "Search Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!string.IsNullOrWhiteSpace(result.StatusNotice))
            {
                ShowTemporaryStatus(result.StatusNotice);
            }
        }
    }
}
