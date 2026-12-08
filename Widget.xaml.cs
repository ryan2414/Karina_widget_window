using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Karina;

public partial class Widget : Window
{
    private const long DisplayIntervalMs = 30 * 60 * 1000;
    private const long DisplayDurationMs = 10 * 1000;
    private const int CornerSize = 48;
    private const int RightMargin = 12;
    private const int BottomMargin = 8;
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Karina", "settings.json");
    private static readonly string PhotoFolder = ResolvePhotoFolder();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Forms.NotifyIcon tray;
    private readonly string[] photos = typeof(Widget).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("Karina.Assets.", StringComparison.Ordinal) &&
                       !name.StartsWith("Karina.Assets.Masks.", StringComparison.Ordinal))
        .ToArray();
    private Preferences preferences = ReadPreferences();
    private int photoIndex = -1;
    private string? customPhotoPath;
    private long nextDisplayAt;
    private long hideAt;
    private bool cursorWasInCorner;
    private bool shownByHover;

    public Widget()
    {
        InitializeComponent();
        Topmost = preferences.AlwaysOnTop;
        var menu = new Forms.ContextMenuStrip();
        var visibility = new Forms.ToolStripMenuItem("위젯 숨기기");
        visibility.Click += (_, _) => ToggleVisibility();
        menu.Items.Add("사진 바꾸기", null, (_, _) => ChangePhoto());
        menu.Items.Add("내 사진 폴더 열기", null, (_, _) => OpenPhotoFolder());
        menu.Items.Add("퇴근 시간 설정", null, (_, _) => EditSchedule());
        var topmost = new Forms.ToolStripMenuItem("항상 위에 표시") { Checked = Topmost };
        topmost.Click += (_, _) =>
        {
            if (SavePreferences(preferences with { AlwaysOnTop = !Topmost }))
                topmost.Checked = Topmost = preferences.AlwaysOnTop;
        };
        menu.Items.Add(topmost);
        var automaticDisplay = new Forms.ToolStripMenuItem("30분마다 10초 표시")
        {
            Checked = preferences.AutomaticDisplay
        };
        automaticDisplay.Click += (_, _) =>
        {
            if (!SavePreferences(preferences with { AutomaticDisplay = !preferences.AutomaticDisplay }))
                return;

            automaticDisplay.Checked = preferences.AutomaticDisplay;
            ApplyDisplayMode(Environment.TickCount64);
        };
        menu.Items.Add(automaticDisplay);
        menu.Items.Add(visibility);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("사용 설명서", null, (_, _) => new HelpWindow().ShowDialog());
        menu.Items.Add("종료", null, (_, _) => Close());
        tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "카리나 퇴근 위젯",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => ToggleVisibility();
        IsVisibleChanged += (_, _) =>
        {
            visibility.Text = IsVisible ? "위젯 숨기기"
                : preferences.AutomaticDisplay ? "지금 10초 표시" : "위젯 표시";
        };

        ChangePhoto();
        Refresh();
        var startedAt = Environment.TickCount64;
        nextDisplayAt = startedAt + DisplayIntervalMs;
        hideAt = startedAt + DisplayDurationMs;
        timer.Tick += (_, _) => UpdateDisplay(Environment.TickCount64);
        timer.Start();
        hoverTimer.Tick += (_, _) => CheckCursor();
        hoverTimer.Start();
        Closed += (_, _) =>
        {
            hoverTimer.Stop();
            timer.Stop();
            tray.Dispose();
            menu.Dispose();
        };
    }

    private void UpdateDisplay(long now)
    {
        if (preferences.AutomaticDisplay && IsVisible && !shownByHover && now >= hideAt)
            Hide();

        if (preferences.AutomaticDisplay && now >= nextDisplayAt)
        {
            nextDisplayAt = now + DisplayIntervalMs;
            ShowWidget(now);
        }
        else if (IsVisible)
        {
            Refresh();
        }
    }

    private void ApplyDisplayMode(long now)
    {
        shownByHover = false;
        if (preferences.AutomaticDisplay)
        {
            nextDisplayAt = now + DisplayIntervalMs;
            hideAt = now + DisplayDurationMs;
        }
        else if (!IsVisible)
        {
            ShowWidget(now);
        }
    }

    private void ShowWidget(long now)
    {
        shownByHover = false;
        RefreshPhoto(PhotoFolder, keepBuiltIn: true);
        hideAt = now + DisplayDurationMs;
        Refresh();
        Show();
    }

    private void Refresh()
    {
        var message = Schedule.MessageAt(DateTime.Now, preferences);
        if (Message.Text != message)
            Message.Text = message;

        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - RightMargin;
        Top = area.Bottom - Height - BottomMargin;
    }

    private void CheckCursor()
    {
        var screen = Forms.Screen.PrimaryScreen;
        if (screen is null)
            return;

        var pointer = Forms.Cursor.Position;
        var area = screen.WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        var onPrimaryScreen = screen.Bounds.Contains(pointer);
        var inCorner = onPrimaryScreen &&
            pointer.X >= area.Right - CornerSize * dpi.DpiScaleX &&
            pointer.Y >= area.Bottom - CornerSize * dpi.DpiScaleY;
        var nearWidget = onPrimaryScreen &&
            pointer.X >= area.Right - (Width + RightMargin) * dpi.DpiScaleX &&
            pointer.Y >= area.Bottom - (Height + BottomMargin) * dpi.DpiScaleY;
        UpdateHover(inCorner, nearWidget);
    }

    private void UpdateHover(bool inCorner, bool nearWidget)
    {
        var enteredCorner = inCorner && !cursorWasInCorner;
        cursorWasInCorner = inCorner;

        if (shownByHover && !nearWidget)
        {
            shownByHover = false;
            Hide();
        }
        else if (!IsVisible && enteredCorner)
        {
            ShowWidget(Environment.TickCount64);
            shownByHover = true;
        }
    }

    private void ChangePhoto() => RefreshPhoto(PhotoFolder, keepBuiltIn: false);

    private void RefreshPhoto(string folder, bool keepBuiltIn)
    {
        if (TryShowCustomPhoto(folder))
            return;

        if (keepBuiltIn && customPhotoPath is null)
            return;

        if (customPhotoPath is not null)
        {
            customPhotoPath = null;
            photoIndex = -1;
        }

        ChangeBuiltInPhoto();
    }

    private void OpenPhotoFolder()
    {
        try
        {
            Directory.CreateDirectory(PhotoFolder);
            using var process = Process.Start(new ProcessStartInfo(PhotoFolder)
            {
                UseShellExecute = true,
                Verb = "open"
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            MessageBox.Show("내 사진 폴더를 열지 못했습니다.", Title);
        }
    }

    private static string ResolvePhotoFolder()
    {
        for (var parent = new DirectoryInfo(AppContext.BaseDirectory); parent is not null; parent = parent.Parent)
        {
            if (File.Exists(Path.Combine(parent.FullName, "Karina.csproj")))
                return Path.Combine(parent.FullName, "CustomPhotos");
        }

        return Path.Combine(AppContext.BaseDirectory, "CustomPhotos");
    }

    private bool TryShowCustomPhoto(string folder)
    {
        string[] files;
        try
        {
            files = Directory.EnumerateFiles(folder)
                .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
                .ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        Random.Shared.Shuffle(files);
        foreach (var file in files.OrderBy(path => StringComparer.OrdinalIgnoreCase.Equals(path, customPhotoPath)))
        {
            try
            {
                using var stream = File.OpenRead(file);
                var bitmap = LoadBitmap(stream, decodePixelWidth: 900);
                Photo.Source = bitmap;
                Photo.OpacityMask = null;
                customPhotoPath = file;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                          FileFormatException or NotSupportedException)
            {
                // A file may still be copying into the folder or may have been removed.
            }
        }

        return false;
    }

    private void ChangeBuiltInPhoto()
    {
        if (photos.Length == 0 || (photos.Length == 1 && photoIndex == 0))
            return;

        int next = Random.Shared.Next(photoIndex < 0 ? photos.Length : photos.Length - 1);
        if (photoIndex >= 0 && next >= photoIndex)
            next++;

        var resource = photos[next];
        var maskName = resource.Replace("Karina.Assets.", "Karina.Assets.Masks.", StringComparison.Ordinal);
        using var photo = typeof(Widget).Assembly.GetManifestResourceStream(resource)!;
        using var mask = typeof(Widget).Assembly.GetManifestResourceStream(maskName);
        var original = LoadBitmap(photo);
        var silhouette = mask is null ? null : LoadBitmap(mask);
        if (silhouette is not null && silhouette.PixelWidth == original.PixelWidth &&
            silhouette.PixelHeight == original.PixelHeight)
        {
            var bounds = VisibleBounds(silhouette);
            Photo.Source = new CroppedBitmap(original, bounds);
            Photo.OpacityMask = new ImageBrush(new CroppedBitmap(silhouette, bounds));
        }
        else
        {
            Photo.Source = original;
            Photo.OpacityMask = silhouette is null ? null : new ImageBrush(silhouette);
        }
        photoIndex = next;
    }

    private static Int32Rect VisibleBounds(BitmapSource mask)
    {
        const int padding = 8;
        var width = mask.PixelWidth;
        var height = mask.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        new FormatConvertedBitmap(mask, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, stride, 0);

        int left = width, top = height, right = 0, bottom = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (pixels[y * stride + x * 4 + 3] < 128)
                    continue;

                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = y;
            }
        }

        if (left == width)
            return new Int32Rect(0, 0, width, height);

        left = Math.Max(0, left - padding);
        top = Math.Max(0, top - padding);
        right = Math.Min(width, right + padding + 1);
        bottom = Math.Min(height, bottom + padding + 1);
        return new Int32Rect(left, top, right - left, bottom - top);
    }

    private static BitmapImage LoadBitmap(Stream stream, int decodePixelWidth = 0)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = decodePixelWidth;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ToggleVisibility()
    {
        if (IsVisible)
        {
            shownByHover = false;
            Hide();
        }
        else
            ShowWidget(Environment.TickCount64);
    }

    private void EditSchedule()
    {
        var inputs = new StackPanel { Margin = new Thickness(16) };
        var weekdays = new TextBox { Text = preferences.Weekdays.ToString("HH:mm"), MaxLength = 5 };
        var saturday = new TextBox { Text = preferences.Saturday.ToString("HH:mm"), MaxLength = 5 };
        inputs.Children.Add(new Label { Content = "월~금 퇴근 시간 (HH:mm)", Target = weekdays });
        inputs.Children.Add(weekdays);
        inputs.Children.Add(new Label { Content = "토요일 퇴근 시간 (HH:mm)", Target = saturday });
        inputs.Children.Add(saturday);
        var save = new Button { Content = "저장", IsDefault = true, Margin = new Thickness(0, 12, 0, 0) };
        inputs.Children.Add(save);

        var dialog = new Window
        {
            Title = "퇴근 시간 설정",
            Width = 260,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = inputs
        };
        dialog.Loaded += (_, _) => weekdays.Focus();
        save.Click += (_, _) =>
        {
            if (!TimeOnly.TryParseExact(weekdays.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var weekdayTime) ||
                !TimeOnly.TryParseExact(saturday.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var saturdayTime))
            {
                MessageBox.Show(dialog, "24시간 형식으로 입력해 주세요. 예: 17:18", dialog.Title);
                return;
            }

            if (SavePreferences(preferences with { Weekdays = weekdayTime, Saturday = saturdayTime }))
                dialog.DialogResult = true;
        };
        dialog.ShowDialog();
        Refresh();
    }

    private static Preferences ReadPreferences()
    {
        try
        {
            return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsPath)) ?? new Preferences();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Preferences();
        }
    }

    private bool SavePreferences(Preferences updated)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var temporary = SettingsPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated));
            File.Move(temporary, SettingsPath, overwrite: true);
            preferences = updated;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("설정을 저장하지 못했습니다.", "카리나 퇴근 위젯");
            return false;
        }
    }
}
