using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VortexDownloader.Models;
using VortexDownloader.Services;

namespace VortexDownloader
{
    public partial class MainWindow : Window
    {
        private readonly SettingsService _settingsService;
        private readonly YtDlpService _ytDlpService;
        private readonly EngineInstaller _engineInstaller;
        private readonly Dictionary<string, CancellationTokenSource> _activeItemCts;
        private readonly DispatcherTimer _clipboardTimer;

        private AppSettings _settings;
        private EngineStatus _engines;
        private MediaInfo _currentPreview;
        private CancellationTokenSource _previewCts;
        private CancellationTokenSource _engineInstallCts;
        private bool _isLoadingSettings;
        private bool _isInstallingEngines;
        private bool _isSmokeTest;
        private string _lastClipboardText;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;

            QueueItems = new ObservableCollection<DownloadItem>();
            HistoryItems = new ObservableCollection<HistoryEntry>();

            _settingsService = new SettingsService();
            _ytDlpService = new YtDlpService();
            _engineInstaller = new EngineInstaller();
            _activeItemCts = new Dictionary<string, CancellationTokenSource>();

            _clipboardTimer = new DispatcherTimer();
            _clipboardTimer.Interval = TimeSpan.FromMilliseconds(1200);
            _clipboardTimer.Tick += ClipboardTimer_Tick;

            LoadInitialState();
        }

        public ObservableCollection<DownloadItem> QueueItems { get; private set; }
        public ObservableCollection<HistoryEntry> HistoryItems { get; private set; }

        public void RunSmokeCheck()
        {
            _isSmokeTest = true;
            TxtUrls.Text = "https://www.youtube.com/watch?v=dQw4w9WgXcQ\nhttps://www.tiktok.com/@a/video/1\nhttps://www.instagram.com/reel/abc/";
            if (BadgeYouTube.Opacity < 0.9 || BadgeTikTok.Opacity < 0.9 || BadgeInstagram.Opacity < 0.9)
            {
                throw new InvalidOperationException("Platform detection badges failed in smoke check.");
            }
            if (CmbPreset.Items.Count < 10)
            {
                throw new InvalidOperationException("Format presets failed to load.");
            }
            DownloadItem sample = new DownloadItem();
            sample.Url = "https://www.tiktok.com/@a/video/1";
            sample.Platform = PlatformKind.TikTok;
            sample.Status = DownloadStatus.Downloading;
            sample.IsIndeterminate = true;
            QueueItems.Add(sample);
            UpdateLayout();
            Show();
            UpdateLayout();
            Close();
        }

        private void LoadInitialState()
        {
            _isLoadingSettings = true;
            try
            {
                _settings = _settingsService.LoadSettings();

                CmbPreset.ItemsSource = FormatPresets.GetAll();
                CmbPreset.SelectedItem = FormatPresets.Find(_settings.DefaultPreset);

                ChkEmbedThumb.IsChecked = _settings.EmbedThumbnail;
                ChkEmbedMeta.IsChecked = _settings.EmbedMetadata;
                ChkSubtitles.IsChecked = _settings.DownloadSubtitles;
                ChkPlaylist.IsChecked = _settings.AllowPlaylist;
                ChkClipboardWatch.IsChecked = _settings.ClipboardAutoCatch;

                TxtSettingsOutputDir.Text = _settings.OutputDirectory;
                TxtSavePathHint.Text = "Saving to: " + _settings.OutputDirectory;
                ChkOrganizeByPlatform.IsChecked = _settings.OrganizeByPlatform;
                ChkSkipExisting.IsChecked = _settings.SkipExisting;

                SelectComboByTag(CmbConcurrency, _settings.MaxConcurrentDownloads.ToString());
                SelectComboByTag(CmbCookieMode, _settings.CookieMode.ToString());
                TxtCookiesFile.Text = _settings.CookiesFilePath ?? "";
                RowCookiesFile.Visibility = _settings.CookieMode == CookieMode.CookiesFile
                    ? Visibility.Visible
                    : Visibility.Collapsed;

                List<HistoryEntry> history = _settingsService.LoadHistory();
                for (int i = 0; i < history.Count; i++)
                {
                    HistoryItems.Add(history[i]);
                }

                if (_settings.ClipboardAutoCatch)
                {
                    _clipboardTimer.Start();
                }

                UpdateQueueSummary();
            }
            finally
            {
                _isLoadingSettings = false;
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await RefreshEngineStatusAsync().ConfigureAwait(true);
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _clipboardTimer.Stop();

            if (_previewCts != null)
            {
                _previewCts.Cancel();
            }
            if (_engineInstallCts != null)
            {
                _engineInstallCts.Cancel();
            }

            List<CancellationTokenSource> list = _activeItemCts.Values.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                try { list[i].Cancel(); }
                catch { }
            }

            _ytDlpService.CancelAllActive();
            if (!_isSmokeTest)
            {
                SaveCurrentSettings();
                _settingsService.SaveHistory(HistoryItems.ToList());
            }
        }

        private async Task RefreshEngineStatusAsync()
        {
            SetFooterStatus("Checking download engines...");
            _engines = await EngineLocator.InspectWithVersionsAsync().ConfigureAwait(true);

            DotYtDlp.Fill = BrushFromHex(_engines.HasYtDlp ? "#10B981" : "#EF4444");
            DotFfmpeg.Fill = BrushFromHex(_engines.HasFfmpeg ? "#10B981" : "#EF4444");
            DotDeno.Fill = BrushFromHex(_engines.HasDeno ? "#10B981" : "#F59E0B");

            if (_engines.IsFullyReady)
            {
                BannerEngines.Visibility = Visibility.Collapsed;
                BtnHeaderInstallEngines.Content = "Update Engines";
                SetFooterStatus("All download engines ready.");
            }
            else
            {
                BannerEngines.Visibility = Visibility.Visible;
                BtnHeaderInstallEngines.Content = "Install Engines";

                List<string> missing = new List<string>();
                if (!_engines.HasYtDlp) missing.Add("yt-dlp");
                if (!_engines.HasFfmpeg) missing.Add("FFmpeg");
                if (!_engines.HasDeno) missing.Add("Deno (YouTube JS runtime)");

                TxtEngineBannerTitle.Text = "Missing engine components: " + string.Join(", ", missing.ToArray());
                TxtEngineBannerDesc.Text = "Click 'Setup Engines' to download the official binaries directly into Vortex Downloader's tools folder.";
                SetFooterStatus("Click 'Install Engines' to finish one-time setup.");
            }

            TxtEngineDiagnostics.Text = string.Format(
                "Tools folder : {0}\n" +
                "yt-dlp.exe   : {1}\n" +
                "ffmpeg.exe   : {2}\n" +
                "deno.exe     : {3}",
                _engines.TargetToolsDirectory,
                _engines.HasYtDlp ? string.Format("{0}  ({1})", _engines.YtDlpPath, _engines.YtDlpVersion) : "NOT INSTALLED",
                _engines.HasFfmpeg ? string.Format("{0}  ({1})", _engines.FfmpegPath, _engines.FfmpegVersion) : "NOT INSTALLED",
                _engines.HasDeno ? string.Format("{0}  ({1})", _engines.DenoPath, _engines.DenoVersion) : "NOT INSTALLED");
        }

        private async void BtnInstallEngines_Click(object sender, RoutedEventArgs e)
        {
            await InstallOrUpdateEnginesAsync(false);
        }

        private async void BtnUpdateAllEngines_Click(object sender, RoutedEventArgs e)
        {
            NavDownloader.IsChecked = true;
            await InstallOrUpdateEnginesAsync(true);
        }

        private async Task InstallOrUpdateEnginesAsync(bool forceAll)
        {
            if (_isInstallingEngines)
            {
                return;
            }

            _isInstallingEngines = true;
            _engineInstallCts = new CancellationTokenSource();

            BannerEngines.Visibility = Visibility.Visible;
            PrgEngineInstall.Visibility = Visibility.Visible;
            PrgEngineInstall.IsIndeterminate = true;
            PrgEngineInstall.Value = 0;
            BtnBannerInstall.IsEnabled = false;
            BtnHeaderInstallEngines.IsEnabled = false;
            BtnBannerCancel.Visibility = Visibility.Visible;

            try
            {
                string targetDir = EngineLocator.GetPreferredToolsDirectory();
                IProgress<EngineInstallProgress> progress = new Progress<EngineInstallProgress>(delegate(EngineInstallProgress p)
                {
                    TxtEngineBannerTitle.Text = p.Stage;
                    TxtEngineBannerDesc.Text = "Installing into " + targetDir;
                    PrgEngineInstall.IsIndeterminate = p.IsIndeterminate;
                    PrgEngineInstall.Value = p.Percent;
                    SetFooterStatus(p.Stage);
                });

                await _engineInstaller.InstallOrUpdateAllAsync(
                    targetDir,
                    forceAll,
                    progress,
                    _engineInstallCts.Token).ConfigureAwait(true);

                await RefreshEngineStatusAsync().ConfigureAwait(true);
                SetFooterStatus("Engines installed and verified.");
            }
            catch (OperationCanceledException)
            {
                TxtEngineBannerTitle.Text = "Engine installation cancelled";
                SetFooterStatus("Engine setup cancelled.");
            }
            catch (Exception ex)
            {
                TxtEngineBannerTitle.Text = "Engine download error";
                TxtEngineBannerDesc.Text = ex.Message;
                SetFooterStatus("Engine installation failed: " + ex.Message);
                MessageBox.Show(
                    "Could not download engines:\n\n" + ex.Message +
                    "\n\nPlease check your internet connection or place yt-dlp.exe, ffmpeg.exe, and deno.exe inside:\n" +
                    EngineLocator.GetPreferredToolsDirectory(),
                    "Vortex Downloader Engine Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            finally
            {
                _isInstallingEngines = false;
                PrgEngineInstall.Visibility = Visibility.Collapsed;
                BtnBannerInstall.IsEnabled = true;
                BtnHeaderInstallEngines.IsEnabled = true;
                BtnBannerCancel.Visibility = Visibility.Collapsed;
                if (_engineInstallCts != null)
                {
                    _engineInstallCts.Dispose();
                    _engineInstallCts = null;
                }
            }
        }

        private void BtnCancelEngineInstall_Click(object sender, RoutedEventArgs e)
        {
            if (_engineInstallCts != null)
            {
                _engineInstallCts.Cancel();
            }
        }

        private void NavTab_Changed(object sender, RoutedEventArgs e)
        {
            if (PanelDownloader == null || PanelHistory == null || PanelSettings == null)
            {
                return;
            }

            PanelDownloader.Visibility = NavDownloader.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelHistory.Visibility = NavHistory.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelSettings.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void TxtUrls_TextChanged(object sender, TextChangedEventArgs e)
        {
            string text = TxtUrls.Text ?? "";
            TxtUrlPlaceholder.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

            List<string> urls = PlatformHelper.ExtractUrls(text);
            bool hasYt = false;
            bool hasTt = false;
            bool hasIg = false;

            for (int i = 0; i < urls.Count; i++)
            {
                PlatformKind k = PlatformHelper.Detect(urls[i]);
                if (k == PlatformKind.YouTube) hasYt = true;
                else if (k == PlatformKind.TikTok) hasTt = true;
                else if (k == PlatformKind.Instagram) hasIg = true;
            }

            BadgeYouTube.Opacity = hasYt ? 1.0 : 0.45;
            BadgeTikTok.Opacity = hasTt ? 1.0 : 0.45;
            BadgeInstagram.Opacity = hasIg ? 1.0 : 0.45;

            BtnDownload.Content = urls.Count > 1
                ? string.Format("Download All ({0})", urls.Count)
                : "Download Now";
        }

        private void BtnPaste_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText().Trim();
                    if (!string.IsNullOrEmpty(clip))
                    {
                        if (string.IsNullOrWhiteSpace(TxtUrls.Text))
                        {
                            TxtUrls.Text = clip;
                        }
                        else if (!TxtUrls.Text.Contains(clip))
                        {
                            TxtUrls.Text = TxtUrls.Text.TrimEnd() + Environment.NewLine + clip;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private void BtnClearUrl_Click(object sender, RoutedEventArgs e)
        {
            TxtUrls.Clear();
            CardPreview.Visibility = Visibility.Collapsed;
            _currentPreview = null;
        }

        private void ChkClipboardWatch_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;
            _settings.ClipboardAutoCatch = ChkClipboardWatch.IsChecked == true;
            SaveCurrentSettings();

            if (_settings.ClipboardAutoCatch)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        _lastClipboardText = Clipboard.GetText();
                    }
                }
                catch { }
                _clipboardTimer.Start();
                SetFooterStatus("Clipboard auto-catch enabled for YouTube, TikTok, and Instagram links.");
            }
            else
            {
                _clipboardTimer.Stop();
                SetFooterStatus("Clipboard auto-catch disabled.");
            }
        }

        private void ClipboardTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                string clip = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(clip) || clip == _lastClipboardText)
                {
                    return;
                }
                _lastClipboardText = clip;

                if (PlatformHelper.IsSupportedSocialUrl(clip))
                {
                    List<string> newUrls = PlatformHelper.ExtractUrls(clip);
                    if (newUrls.Count > 0)
                    {
                        string existing = TxtUrls.Text ?? "";
                        List<string> toAdd = new List<string>();
                        for (int i = 0; i < newUrls.Count; i++)
                        {
                            if (!existing.Contains(newUrls[i]))
                            {
                                toAdd.Add(newUrls[i]);
                            }
                        }

                        if (toAdd.Count > 0)
                        {
                            TxtUrls.Text = string.IsNullOrWhiteSpace(existing)
                                ? string.Join(Environment.NewLine, toAdd.ToArray())
                                : existing.TrimEnd() + Environment.NewLine + string.Join(Environment.NewLine, toAdd.ToArray());
                            SetFooterStatus("Captured link from clipboard: " + toAdd[0]);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private async void BtnPreview_Click(object sender, RoutedEventArgs e)
        {
            List<string> urls = PlatformHelper.ExtractUrls(TxtUrls.Text);
            if (urls.Count == 0)
            {
                MessageBox.Show("Please paste a valid YouTube, TikTok, or Instagram link first.", "Vortex Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_engines == null || !_engines.HasYtDlp)
            {
                await RefreshEngineStatusAsync().ConfigureAwait(true);
                if (!_engines.HasYtDlp)
                {
                    MessageBox.Show("Please click 'Install Engines' first so Vortex Downloader can fetch video metadata.", "Vortex Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }

            if (_previewCts != null)
            {
                _previewCts.Cancel();
                _previewCts.Dispose();
            }
            _previewCts = new CancellationTokenSource();

            BtnPreview.IsEnabled = false;
            BtnPreview.Content = "Fetching...";
            SetFooterStatus("Fetching media info...");

            try
            {
                MediaInfo info = await _ytDlpService.FetchMediaInfoAsync(
                    urls[0],
                    _engines,
                    _settings,
                    ChkPlaylist.IsChecked == true,
                    _previewCts.Token).ConfigureAwait(true);

                _currentPreview = info;
                ShowPreviewCard(info);
                SetFooterStatus("Preview loaded: " + info.Title);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SetFooterStatus("Preview failed: " + ex.Message);
                MessageBox.Show("Could not fetch video info:\n\n" + ex.Message, "Preview Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                BtnPreview.IsEnabled = true;
                BtnPreview.Content = "Preview Info";
            }
        }

        private void ShowPreviewCard(MediaInfo info)
        {
            TxtPreviewTitle.Text = info.Title;
            TxtPreviewUploader.Text = string.IsNullOrWhiteSpace(info.Uploader)
                ? PlatformHelper.GetDisplayName(info.Platform)
                : info.Uploader;
            TxtPreviewDuration.Text = info.DurationFormatted;
            TxtPreviewQuality.Text = info.ResolutionSummary;
            TxtPreviewPlatform.Text = PlatformHelper.GetShortBadge(info.Platform);
            PreviewPlatformBadge.Background = BrushFromHex(PlatformHelper.GetAccentHex(info.Platform));

            ImgPreviewThumb.Source = null;
            if (!string.IsNullOrWhiteSpace(info.ThumbnailUrl))
            {
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(info.ThumbnailUrl, UriKind.Absolute);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    ImgPreviewThumb.Source = bmp;
                }
                catch
                {
                }
            }

            CardPreview.Visibility = Visibility.Visible;
        }

        private void BtnQueuePreview_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPreview != null)
            {
                EnqueueUrl(_currentPreview.Url, _currentPreview);
                CardPreview.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnClosePreview_Click(object sender, RoutedEventArgs e)
        {
            CardPreview.Visibility = Visibility.Collapsed;
        }

        private async void BtnDownload_Click(object sender, RoutedEventArgs e)
        {
            List<string> urls = PlatformHelper.ExtractUrls(TxtUrls.Text);
            if (urls.Count == 0)
            {
                MessageBox.Show("Please paste at least one YouTube, TikTok, or Instagram link.", "Vortex Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_engines == null || !_engines.HasYtDlp)
            {
                await RefreshEngineStatusAsync().ConfigureAwait(true);
                if (!_engines.HasYtDlp)
                {
                    MessageBoxResult res = MessageBox.Show(
                        "Download engines (yt-dlp, FFmpeg, Deno) are not installed yet.\n\nDownload and install them automatically now?",
                        "Vortex Downloader Setup Required",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (res == MessageBoxResult.Yes)
                    {
                        await InstallOrUpdateEnginesAsync(false);
                        if (_engines == null || !_engines.HasYtDlp)
                        {
                            return;
                        }
                    }
                    else
                    {
                        return;
                    }
                }
            }

            for (int i = 0; i < urls.Count; i++)
            {
                MediaInfo matchedPreview = (_currentPreview != null &&
                    _currentPreview.Url.Equals(urls[i], StringComparison.OrdinalIgnoreCase))
                    ? _currentPreview
                    : null;

                EnqueueUrl(urls[i], matchedPreview);
            }

            TxtUrls.Clear();
            CardPreview.Visibility = Visibility.Collapsed;
            _currentPreview = null;
        }

        private void EnqueueUrl(string url, MediaInfo preview)
        {
            FormatPresetItem selectedPreset = CmbPreset.SelectedItem as FormatPresetItem;
            FormatPresetKind presetKind = selectedPreset != null ? selectedPreset.Kind : _settings.DefaultPreset;

            DownloadItem item = new DownloadItem();
            item.Url = url;
            item.Platform = PlatformHelper.Detect(url);
            item.PresetKind = presetKind;
            item.EmbedThumbnail = ChkEmbedThumb.IsChecked == true;
            item.EmbedMetadata = ChkEmbedMeta.IsChecked == true;
            item.DownloadSubtitles = ChkSubtitles.IsChecked == true;
            item.DownloadPlaylist = ChkPlaylist.IsChecked == true;
            item.OutputDirectory = YtDlpService.ResolveTargetDirectory(_settings, item.Platform);

            if (preview != null)
            {
                item.Title = preview.Title;
                item.Uploader = preview.Uploader;
                item.ThumbnailUrl = preview.ThumbnailUrl;
            }

            QueueItems.Insert(0, item);
            UpdateQueueSummary();
            ScheduleQueueProcessing();
        }

        private void ScheduleQueueProcessing()
        {
            int runningCount = 0;
            for (int i = 0; i < QueueItems.Count; i++)
            {
                DownloadStatus st = QueueItems[i].Status;
                if (st == DownloadStatus.FetchingInfo || st == DownloadStatus.Downloading || st == DownloadStatus.Processing)
                {
                    runningCount++;
                }
            }

            int maxConcurrent = Math.Max(1, _settings.MaxConcurrentDownloads);
            if (runningCount >= maxConcurrent)
            {
                return;
            }

            List<DownloadItem> queued = new List<DownloadItem>();
            for (int i = QueueItems.Count - 1; i >= 0; i--)
            {
                if (QueueItems[i].Status == DownloadStatus.Queued)
                {
                    queued.Add(QueueItems[i]);
                }
            }

            for (int i = 0; i < queued.Count && runningCount < maxConcurrent; i++)
            {
                runningCount++;
                StartDownloadItemAsync(queued[i]);
            }
        }

        private async void StartDownloadItemAsync(DownloadItem item)
        {
            CancellationTokenSource cts = new CancellationTokenSource();
            _activeItemCts[item.Id] = cts;

            try
            {
                await _ytDlpService.RunDownloadAsync(
                    item,
                    _engines,
                    _settings,
                    delegate(Action act) { Dispatcher.BeginInvoke(act); },
                    cts.Token).ConfigureAwait(true);

                if (item.Status == DownloadStatus.Completed)
                {
                    RecordHistoryEntry(item);
                    SetFooterStatus("Completed: " + item.Title);
                }
                else if (item.Status == DownloadStatus.Failed)
                {
                    SetFooterStatus("Failed: " + item.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                item.Status = DownloadStatus.Failed;
                item.IsIndeterminate = false;
                item.ErrorMessage = ex.Message;
                item.StatusDetail = ex.Message;
                item.AppendLog("ERROR: " + ex.Message);
            }
            finally
            {
                _activeItemCts.Remove(item.Id);
                cts.Dispose();
                UpdateQueueSummary();
                ScheduleQueueProcessing();
            }
        }

        private void RecordHistoryEntry(DownloadItem item)
        {
            HistoryEntry entry = new HistoryEntry();
            entry.Id = item.Id;
            entry.Url = item.Url;
            entry.Title = item.Title;
            entry.Uploader = item.Uploader;
            entry.Platform = item.Platform;
            entry.PresetKind = item.PresetKind;
            entry.OutputFilePath = item.OutputFilePath;
            entry.OutputDirectory = item.OutputDirectory;
            entry.SizeText = item.SizeText;
            entry.CompletedAt = DateTime.Now;

            HistoryItems.Insert(0, entry);
            _settingsService.SaveHistory(HistoryItems.ToList());
        }

        private void UpdateQueueSummary()
        {
            int active = 0;
            int done = 0;
            for (int i = 0; i < QueueItems.Count; i++)
            {
                DownloadStatus st = QueueItems[i].Status;
                if (st == DownloadStatus.Queued || st == DownloadStatus.FetchingInfo || st == DownloadStatus.Downloading || st == DownloadStatus.Processing)
                {
                    active++;
                }
                else if (st == DownloadStatus.Completed)
                {
                    done++;
                }
            }

            TxtQueueSummary.Text = string.Format("  •  {0} total  ({1} active, {2} done)", QueueItems.Count, active, done);
        }

        private void BtnItemOpen_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            DownloadItem item = btn != null ? btn.Tag as DownloadItem : null;
            if (item != null)
            {
                ShortcutHelper.OpenFile(item.OutputFilePath);
            }
        }

        private void BtnItemFolder_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            DownloadItem item = btn != null ? btn.Tag as DownloadItem : null;
            if (item != null)
            {
                ShortcutHelper.OpenFolderOrSelectFile(item.OutputFilePath, item.OutputDirectory ?? _settings.OutputDirectory);
            }
        }

        private void BtnItemCancel_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            DownloadItem item = btn != null ? btn.Tag as DownloadItem : null;
            if (item == null) return;

            CancellationTokenSource cts;
            if (_activeItemCts.TryGetValue(item.Id, out cts))
            {
                cts.Cancel();
            }
            else if (item.Status == DownloadStatus.Queued)
            {
                item.Status = DownloadStatus.Cancelled;
                item.StatusDetail = "Cancelled";
                UpdateQueueSummary();
            }
        }

        private void BtnItemRetry_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            DownloadItem item = btn != null ? btn.Tag as DownloadItem : null;
            if (item == null) return;

            item.Status = DownloadStatus.Queued;
            item.Progress = 0;
            item.IsIndeterminate = false;
            item.ErrorMessage = string.Empty;
            item.StatusDetail = "Waiting in queue";
            UpdateQueueSummary();
            ScheduleQueueProcessing();
        }

        private void BtnItemRemove_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            DownloadItem item = btn != null ? btn.Tag as DownloadItem : null;
            if (item == null) return;

            CancellationTokenSource cts;
            if (_activeItemCts.TryGetValue(item.Id, out cts))
            {
                cts.Cancel();
            }

            QueueItems.Remove(item);
            UpdateQueueSummary();
        }

        private void BtnItemLog_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            DownloadItem item = btn != null ? btn.Tag as DownloadItem : null;
            if (item == null) return;

            Window logWin = new Window();
            logWin.Title = "Engine Log — " + item.Title;
            logWin.Width = 760;
            logWin.Height = 460;
            logWin.Background = BrushFromHex("#0B0F17");
            logWin.Foreground = BrushFromHex("#F1F5F9");
            logWin.Owner = this;
            logWin.WindowStartupLocation = WindowStartupLocation.CenterOwner;

            Grid root = new Grid();
            root.Margin = new Thickness(16);
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBox logBox = new TextBox();
            logBox.IsReadOnly = true;
            logBox.Text = string.IsNullOrEmpty(item.LogText) ? "(No output captured yet)" : item.LogText;
            logBox.FontFamily = new FontFamily("Consolas");
            logBox.FontSize = 12;
            logBox.Background = BrushFromHex("#0E141F");
            logBox.Foreground = BrushFromHex("#CBD5E1");
            logBox.BorderBrush = BrushFromHex("#243044");
            logBox.TextWrapping = TextWrapping.Wrap;
            logBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Grid.SetRow(logBox, 0);
            root.Children.Add(logBox);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            Button copyBtn = new Button { Content = "Copy Log", Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(0, 0, 8, 0) };
            copyBtn.Click += delegate { try { Clipboard.SetText(logBox.Text); } catch { } };
            Button closeBtn = new Button { Content = "Close", Style = (Style)FindResource("PrimaryButton") };
            closeBtn.Click += delegate { logWin.Close(); };
            btnRow.Children.Add(copyBtn);
            btnRow.Children.Add(closeBtn);
            Grid.SetRow(btnRow, 1);
            root.Children.Add(btnRow);

            logWin.Content = root;
            logWin.ShowDialog();
        }

        private void BtnClearCompleted_Click(object sender, RoutedEventArgs e)
        {
            for (int i = QueueItems.Count - 1; i >= 0; i--)
            {
                DownloadStatus st = QueueItems[i].Status;
                if (st == DownloadStatus.Completed || st == DownloadStatus.Failed || st == DownloadStatus.Cancelled)
                {
                    QueueItems.RemoveAt(i);
                }
            }
            UpdateQueueSummary();
        }

        private void BtnCancelAll_Click(object sender, RoutedEventArgs e)
        {
            List<CancellationTokenSource> list = _activeItemCts.Values.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                try { list[i].Cancel(); }
                catch { }
            }

            for (int i = 0; i < QueueItems.Count; i++)
            {
                if (QueueItems[i].Status == DownloadStatus.Queued)
                {
                    QueueItems[i].Status = DownloadStatus.Cancelled;
                    QueueItems[i].StatusDetail = "Cancelled";
                }
            }
            UpdateQueueSummary();
        }

        private void BtnHistoryOpen_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            HistoryEntry entry = btn != null ? btn.Tag as HistoryEntry : null;
            if (entry != null)
            {
                if (File.Exists(entry.OutputFilePath))
                {
                    ShortcutHelper.OpenFile(entry.OutputFilePath);
                }
                else
                {
                    MessageBox.Show("File no longer exists at:\n" + entry.OutputFilePath, "Vortex Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        private void BtnHistoryFolder_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            HistoryEntry entry = btn != null ? btn.Tag as HistoryEntry : null;
            if (entry != null)
            {
                ShortcutHelper.OpenFolderOrSelectFile(entry.OutputFilePath, entry.OutputDirectory ?? _settings.OutputDirectory);
            }
        }

        private void BtnHistoryRequeue_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            HistoryEntry entry = btn != null ? btn.Tag as HistoryEntry : null;
            if (entry != null)
            {
                NavDownloader.IsChecked = true;
                EnqueueUrl(entry.Url, null);
            }
        }

        private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
        {
            HistoryItems.Clear();
            _settingsService.SaveHistory(new List<HistoryEntry>());
        }

        private void BtnOpenDownloadsFolder_Click(object sender, RoutedEventArgs e)
        {
            ShortcutHelper.OpenFolderOrSelectFile(null, _settings.OutputDirectory);
        }

        private void BtnBrowseOutputDir_Click(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Choose where Vortex Downloader saves downloaded videos and audio";
                dlg.SelectedPath = _settings.OutputDirectory;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    _settings.OutputDirectory = dlg.SelectedPath;
                    TxtSettingsOutputDir.Text = dlg.SelectedPath;
                    TxtSavePathHint.Text = "Saving to: " + dlg.SelectedPath;
                    SaveCurrentSettings();
                }
            }
        }

        private void BtnBrowseCookiesFile_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = "Select Netscape cookies.txt file";
            dlg.Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*";
            if (dlg.ShowDialog() == true)
            {
                _settings.CookiesFilePath = dlg.FileName;
                TxtCookiesFile.Text = dlg.FileName;
                SaveCurrentSettings();
            }
        }

        private void BtnCreateDesktopShortcut_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = ShortcutHelper.CreateDesktopShortcut();
                SetFooterStatus("Desktop shortcut created: " + path);
                MessageBox.Show("Desktop shortcut created at:\n" + path, "Vortex Downloader", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not create Desktop shortcut:\n" + ex.Message, "Vortex Downloader", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CmbPreset_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings) return;
            FormatPresetItem item = CmbPreset.SelectedItem as FormatPresetItem;
            if (item != null)
            {
                _settings.DefaultPreset = item.Kind;
                SaveCurrentSettings();
            }
        }

        private void QuickOption_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;
            _settings.EmbedThumbnail = ChkEmbedThumb.IsChecked == true;
            _settings.EmbedMetadata = ChkEmbedMeta.IsChecked == true;
            _settings.DownloadSubtitles = ChkSubtitles.IsChecked == true;
            _settings.AllowPlaylist = ChkPlaylist.IsChecked == true;
            SaveCurrentSettings();
        }

        private void SettingsControl_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;
            SaveCurrentSettings();
        }

        private void CmbCookieMode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings) return;
            ComboBoxItem cbi = CmbCookieMode.SelectedItem as ComboBoxItem;
            if (cbi != null && cbi.Tag != null)
            {
                CookieMode parsed;
                if (Enum.TryParse<CookieMode>(cbi.Tag.ToString(), out parsed))
                {
                    _settings.CookieMode = parsed;
                    RowCookiesFile.Visibility = parsed == CookieMode.CookiesFile ? Visibility.Visible : Visibility.Collapsed;
                    SaveCurrentSettings();
                }
            }
        }

        private void SaveCurrentSettings()
        {
            if (_settings == null) return;

            _settings.OrganizeByPlatform = ChkOrganizeByPlatform.IsChecked == true;
            _settings.SkipExisting = ChkSkipExisting.IsChecked == true;

            ComboBoxItem concItem = CmbConcurrency.SelectedItem as ComboBoxItem;
            if (concItem != null && concItem.Tag != null)
            {
                int val;
                if (int.TryParse(concItem.Tag.ToString(), out val))
                {
                    _settings.MaxConcurrentDownloads = val;
                }
            }

            _settingsService.SaveSettings(_settings);
        }

        private void SetFooterStatus(string text)
        {
            TxtFooterStatus.Text = text ?? "Ready";
        }

        private static void SelectComboByTag(ComboBox combo, string tagValue)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                ComboBoxItem cbi = combo.Items[i] as ComboBoxItem;
                if (cbi != null && cbi.Tag != null && cbi.Tag.ToString().Equals(tagValue, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            if (combo.Items.Count > 0)
            {
                combo.SelectedIndex = 0;
            }
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            try
            {
                object converted = ColorConverter.ConvertFromString(hex);
                if (converted is Color)
                {
                    return new SolidColorBrush((Color)converted);
                }
            }
            catch
            {
            }
            return new SolidColorBrush(Colors.Gray);
        }
    }
}
