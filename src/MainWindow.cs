using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace JustFrame.DeskTray
{
    /* 透明毛玻璃三合一桌面工作台主窗口（待办 / 思路 / 待处理文件） */
    internal class MainWindow : Window
    {
        private const int HotkeyId = 0x5444;

        private readonly DataStore _store;
        private readonly AppConfig _config;
        private List<TodoItem> _todos;

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private bool _isTopmost;
        private bool _isExiting;
        private bool _suppressNoteSave;
        private bool _suppressInboxSync;

        private SyncClient _syncClient;
        private DispatcherTimer _syncTimer;
        private DispatcherTimer _syncDebounceTimer;
        private Button _syncStatusBtn;
        private DateTime _lastSyncTime = DateTime.MinValue;

        private Forms.NotifyIcon _trayIcon;
        private FileSystemWatcher _inboxWatcher;
        private DispatcherTimer _inboxRefreshTimer;
        private DispatcherTimer _notesSaveTimer;
        private DispatcherTimer _statusClearTimer;
        private DispatcherTimer _configSaveTimer;
        private DispatcherTimer _clockTimer;
        private DateTime _lastRenderDate = DateTime.Today;
        private TextBlock _clockDateText;
        private TextBlock _clockTimeText;
        private static readonly string[] WeekdayNames = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

        private Border _rootBorder;
        private Grid _contentGrid;
        private ColumnDefinition _leftCol;
        private ColumnDefinition _rightCol;
        private RowDefinition _todoDdlRow;
        private RowDefinition _todoAnytimeRow;
        private RowDefinition _notesRow;
        private RowDefinition _inboxRow;

        private Ellipse _modeDot;
        private Border _modeRing;
        private TextBlock _hotkeyHintText;
        private string _activeHotkeyLabel = "Alt+Q";
        private TextBlock _alphaLabel;
        private Button _pinBtn;
        private Button _lockBtn;

        private TextBlock _todoCountText;
        private TextBox _todoInput;
        private Button _newTodoDateBtn;
        private string _pendingDueDate;
        private StackPanel _todoDdlPanel;
        private StackPanel _todoAnytimePanel;
        private ScrollViewer _todoAnytimeScroller;
        private TextBlock _todoDdlCountText;
        private TextBlock _todoAnytimeCountText;
        private Border _todoDdlEmptyPill;
        private Border _todoAnytimeEmptyPill;
        private string _editingTodoId;

        private Popup _datePopup;
        private Border _datePopupFrame;
        private TextBlock _calMonthText;
        private UniformGrid _calDaysGrid;
        private DateTime _calDisplayMonth;
        private DateTime? _calSelectedDate;
        private TodoItem _datePopupTargetTodo;

        private const double NoteTabSlotWidth = 38.0;

        private TextBlock _notesStatusText;
        private Border _notesHost;
        private Border _notesHintPill;
        private TextBox _notesBox;
        private TranslateTransform _noteTabThumbTransform;
        private TextBlock[] _noteTabLabels;
        private Button _openMdBtn;

        private Border _inboxCard;
        private TextBlock _inboxCountText;
        private TextBlock _dropModeText;
        private Border _dropModeBadge;
        private TextBlock _inboxStatusText;
        private Border _inboxEmptyPill;
        private TextBlock _inboxEmptyText;
        private StackPanel _inboxListPanel;

        private static readonly System.Windows.Media.Brush BrushTextPrimary = CreateBrush(255, 45, 34, 26);
        private static readonly System.Windows.Media.Brush BrushTextSecondary = CreateBrush(255, 86, 67, 52);
        private static readonly System.Windows.Media.Brush BrushTextMuted = CreateBrush(230, 126, 104, 86);
        private static readonly System.Windows.Media.Brush BrushAccent = CreateBrush(255, 148, 98, 56);
        private static readonly System.Windows.Media.Brush BrushCardBg = System.Windows.Media.Brushes.Transparent;
        private static readonly System.Windows.Media.Brush BrushCardBorder = CreateBrush(92, 118, 92, 68);
        private static readonly System.Windows.Media.Brush BrushDropBorder = CreateBrush(225, 148, 98, 56);
        private static readonly System.Windows.Media.Brush BrushInputBg = System.Windows.Media.Brushes.Transparent;
        private static readonly System.Windows.Media.Brush BrushHoverBg = CreateBrush(30, 148, 98, 56);
        private static readonly System.Windows.Media.Brush BrushDueSoon = CreateBrush(255, 178, 92, 14);
        private static readonly System.Windows.Media.Brush BrushDueOverdue = CreateBrush(255, 182, 48, 48);
        private static readonly System.Windows.Media.Brush BrushDueNormal = CreateBrush(255, 86, 67, 52);
        private static readonly System.Windows.Media.Brush BrushDueNormalBg = CreateBrush(28, 148, 98, 56);
        private static readonly System.Windows.Media.Brush BrushDueSoonBg = CreateBrush(40, 184, 98, 18);
        private static readonly System.Windows.Media.Brush BrushDueOverdueBg = CreateBrush(36, 186, 52, 52);
        private static readonly System.Windows.Media.Brush BrushMicroPillBg = CreateBrush(28, 148, 98, 56);
        private static readonly System.Windows.Media.Brush BrushDateSelectedBg = CreateBrush(48, 148, 98, 56);
        private static readonly System.Windows.Media.Brush BrushGlassPill = CreateLiquidGlassBrush(208, 158, 182);
        private static readonly System.Windows.Media.Brush BrushGlassChip = CreateLiquidGlassBrush(216, 174, 196);
        private static readonly System.Windows.Media.Brush BrushGlassChipHover = CreateLiquidGlassBrush(238, 206, 224);
        private static readonly System.Windows.Media.Brush BrushGlassPopup = CreateLiquidGlassBrush(240, 218, 232);
        private static readonly System.Windows.Media.Brush BrushGlassRim = CreateGlassRimBrush(235, 110, 92);
        private static readonly System.Windows.Media.Brush BrushOuterRim = CreateGlassRimBrush(195, 85, 115);
        private static readonly System.Windows.Media.Brush BrushTopSheen = CreateTopSheenBrush();
        private static readonly System.Windows.Media.Brush BrushDividerLine = CreateDividerBrush();
        private static readonly System.Windows.Media.Brush BrushVerticalDividerLine = CreateVerticalDividerBrush();
        private static readonly System.Windows.Media.Brush BrushTransparent = System.Windows.Media.Brushes.Transparent;

        public MainWindow(DataStore store)
        {
            _store = store;
            _config = _store.LoadConfig();
            _todos = _store.LoadTodos();
            _syncClient = new SyncClient(_store);

            InitWindowProperties();
            InstallSlimScrollBarStyle();
            InstallLiquidGlassOverlayStyles();
            InitTimers();
            BuildUi();
            BuildDatePopup();
            BuildTrayIcon();
            InitInboxWatcher();

            LoadInitialData();
            UpdateModeVisuals();
            UpdateAlphaVisual();

            SourceInitialized += OnSourceInitialized;
            Closing += OnWindowClosing;
            LocationChanged += OnWindowGeometryChanged;
            SizeChanged += OnWindowGeometryChanged;
            PreviewKeyDown += OnWindowPreviewKeyDown;
        }

        private void InitWindowProperties()
        {
            Title = "JustFrame-DeskTray";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.CanResize;
            Background = BrushTransparent;
            ShowInTaskbar = false;
            FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Auto);
            MinWidth = 540;
            MinHeight = 360;
            Width = _config.Width;
            Height = _config.Height;

            Rect work = SystemParameters.WorkArea;
            if (_config.Left < 0 || _config.Top < 0 || _config.Left > work.Right - 60 || _config.Top > work.Bottom - 60)
            {
                Left = Math.Max(work.Left + 16, work.Right - Width - 20);
                Top = work.Top + 36;
            }
            else
            {
                Left = _config.Left;
                Top = _config.Top;
            }
        }

        private void InitTimers()
        {
            _inboxRefreshTimer = new DispatcherTimer();
            _inboxRefreshTimer.Interval = TimeSpan.FromMilliseconds(150);
            _inboxRefreshTimer.Tick += delegate
            {
                _inboxRefreshTimer.Stop();
                RefreshInboxList();
                if (!_suppressInboxSync)
                {
                    ScheduleSync();
                }
            };

            _notesSaveTimer = new DispatcherTimer();
            _notesSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
            _notesSaveTimer.Tick += delegate
            {
                _notesSaveTimer.Stop();
                FlushNotes();
            };

            _statusClearTimer = new DispatcherTimer();
            _statusClearTimer.Interval = TimeSpan.FromMilliseconds(2800);
            _statusClearTimer.Tick += delegate
            {
                _statusClearTimer.Stop();
                _inboxStatusText.Text = string.Empty;
            };

            _configSaveTimer = new DispatcherTimer();
            _configSaveTimer.Interval = TimeSpan.FromMilliseconds(350);
            _configSaveTimer.Tick += delegate
            {
                _configSaveTimer.Stop();
                SaveCurrentConfig();
            };

            _clockTimer = new DispatcherTimer();
            _clockTimer.Interval = TimeSpan.FromMilliseconds(500);
            _clockTimer.Tick += delegate { UpdateClockText(); };

            _syncDebounceTimer = new DispatcherTimer();
            _syncDebounceTimer.Interval = TimeSpan.FromMilliseconds(1500);
            _syncDebounceTimer.Tick += delegate
            {
                _syncDebounceTimer.Stop();
                TriggerCloudSync();
            };

            _syncTimer = new DispatcherTimer();
            _syncTimer.Interval = TimeSpan.FromSeconds(30);
            _syncTimer.Tick += delegate { TriggerCloudSync(); };
        }

        private void BuildUi()
        {
            _rootBorder = new Border();
            _rootBorder.BorderThickness = new Thickness(1.2);
            _rootBorder.BorderBrush = BrushOuterRim;
            _rootBorder.CornerRadius = new CornerRadius(16);
            _rootBorder.Margin = new Thickness(0);
            _rootBorder.Background = CreateOuterGlassBrush(_config.TintAlpha, _config.BaseR, _config.BaseG, _config.BaseB);
            _rootBorder.Padding = new Thickness(14, 10, 14, 14);

            Grid outerGrid = new Grid();
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            UIElement topBar = BuildTopBar();
            Grid.SetRow(topBar, 0);
            outerGrid.Children.Add(topBar);

            UIElement clockBar = BuildClockBar();
            Grid.SetRow(clockBar, 1);
            outerGrid.Children.Add(clockBar);

            _contentGrid = new Grid();
            _leftCol = new ColumnDefinition { Width = new GridLength(_config.LeftColRatio, GridUnitType.Star), MinWidth = 185 };
            _rightCol = new ColumnDefinition { Width = new GridLength(_config.RightColRatio, GridUnitType.Star), MinWidth = 260 };
            _contentGrid.ColumnDefinitions.Add(_leftCol);
            _contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            _contentGrid.ColumnDefinitions.Add(_rightCol);

            UIElement todoCard = BuildTodoCard();
            Grid.SetColumn(todoCard, 0);
            _contentGrid.Children.Add(todoCard);

            AddVerticalSplitter(_contentGrid, 1);

            Grid rightGrid = new Grid();
            _notesRow = new RowDefinition { Height = new GridLength(_config.NotesRowRatio, GridUnitType.Star), MinHeight = 110 };
            _inboxRow = new RowDefinition { Height = new GridLength(_config.InboxRowRatio, GridUnitType.Star), MinHeight = 110 };
            rightGrid.RowDefinitions.Add(_notesRow);
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            rightGrid.RowDefinitions.Add(_inboxRow);

            UIElement notesCard = BuildNotesCard();
            Grid.SetRow(notesCard, 0);
            rightGrid.Children.Add(notesCard);

            AddHorizontalSplitter(rightGrid, 1);

            UIElement inboxCard = BuildInboxCard();
            Grid.SetRow(inboxCard, 2);
            rightGrid.Children.Add(inboxCard);

            Grid.SetColumn(rightGrid, 2);
            _contentGrid.Children.Add(rightGrid);

            Grid.SetRow(_contentGrid, 2);
            outerGrid.Children.Add(_contentGrid);

            _rootBorder.Child = outerGrid;
            Content = _rootBorder;
        }

        private UIElement BuildTopBar()
        {
            Grid bar = new Grid();
            bar.Background = BrushTransparent;
            bar.Margin = new Thickness(0, 0, 0, 2);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            bar.MouseLeftButtonDown += delegate (object sender, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed && !_config.IsLocked)
                {
                    DragMove();
                }
            };

            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;

            _modeRing = new Border();
            _modeRing.Width = 13;
            _modeRing.Height = 13;
            _modeRing.CornerRadius = new CornerRadius(6.5);
            _modeRing.Margin = new Thickness(0, 0, 7, 0);
            _modeRing.Background = CreateBrush(42, 148, 98, 56);
            _modeRing.VerticalAlignment = VerticalAlignment.Center;

            _modeDot = new Ellipse();
            _modeDot.Width = 7;
            _modeDot.Height = 7;
            _modeDot.HorizontalAlignment = HorizontalAlignment.Center;
            _modeDot.VerticalAlignment = VerticalAlignment.Center;
            _modeRing.Child = _modeDot;
            left.Children.Add(_modeRing);

            TextBlock title = new TextBlock();
            title.Text = "JustFrame-DeskTray";
            title.FontSize = 13;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = BrushTextPrimary;
            left.Children.Add(title);

            Border hintBadge = new Border();
            hintBadge.Background = BrushMicroPillBg;
            hintBadge.CornerRadius = new CornerRadius(6);
            hintBadge.Padding = new Thickness(5, 1, 5, 1);
            hintBadge.Margin = new Thickness(7, 0, 0, 0);
            hintBadge.VerticalAlignment = VerticalAlignment.Center;

            _hotkeyHintText = new TextBlock();
            _hotkeyHintText.Text = _activeHotkeyLabel;
            _hotkeyHintText.FontSize = 10.5;
            _hotkeyHintText.FontWeight = FontWeights.Normal;
            _hotkeyHintText.Foreground = BrushTextSecondary;
            hintBadge.Child = _hotkeyHintText;
            left.Children.Add(hintBadge);

            Border leftPill = CreateLiquidGlassBox(new CornerRadius(12), new Thickness(10, 4, 10, 4), BrushGlassPill, false);
            leftPill.HorizontalAlignment = HorizontalAlignment.Left;
            leftPill.VerticalAlignment = VerticalAlignment.Center;
            leftPill.Child = left;
            Grid.SetColumn(leftPill, 0);
            bar.Children.Add(leftPill);

            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;

            Button minusBtn = CreateIconButton("−", "降低不透明度");
            minusBtn.Click += delegate { AdjustAlpha(-8); };
            right.Children.Add(minusBtn);

            _alphaLabel = new TextBlock();
            _alphaLabel.FontSize = 11;
            _alphaLabel.FontWeight = FontWeights.Normal;
            _alphaLabel.Foreground = BrushTextSecondary;
            _alphaLabel.VerticalAlignment = VerticalAlignment.Center;
            _alphaLabel.Width = 30;
            _alphaLabel.TextAlignment = TextAlignment.Center;
            right.Children.Add(_alphaLabel);

            Button plusBtn = CreateIconButton("+", "提高不透明度");
            plusBtn.Click += delegate { AdjustAlpha(8); };
            right.Children.Add(plusBtn);

            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 12;
            sep.Background = CreateBrush(64, 110, 84, 62);
            sep.Margin = new Thickness(4, 0, 4, 0);
            sep.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(sep);

            _pinBtn = CreateIconButton("置", "切换置顶呼出 / 贴回壁纸 (Alt+Q)");
            _pinBtn.Click += delegate { ToggleMode(); };
            right.Children.Add(_pinBtn);

            _lockBtn = CreateIconButton("锁", "锁定 / 解锁窗口位置");
            _lockBtn.Click += delegate
            {
                _config.IsLocked = !_config.IsLocked;
                UpdateModeVisuals();
                SaveCurrentConfig();
            };
            right.Children.Add(_lockBtn);

            Button hideBtn = CreateIconButton("×", "收起到系统托盘");
            hideBtn.Click += delegate { Hide(); };
            right.Children.Add(hideBtn);

            Border rightPill = CreateLiquidGlassBox(new CornerRadius(12), new Thickness(6, 2, 5, 2), BrushGlassPill, false);
            rightPill.VerticalAlignment = VerticalAlignment.Center;
            rightPill.Child = right;
            Grid.SetColumn(rightPill, 1);
            bar.Children.Add(rightPill);

            return bar;
        }

        private UIElement BuildClockBar()
        {
            Border pill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(11, 4, 11, 4), BrushGlassPill, false);
            pill.Margin = new Thickness(0, 2, 0, 6);
            pill.MouseLeftButtonDown += delegate (object sender, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed && !_config.IsLocked)
                {
                    DragMove();
                }
            };

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _clockDateText = new TextBlock();
            _clockDateText.FontSize = 12;
            _clockDateText.FontWeight = FontWeights.Normal;
            _clockDateText.Foreground = BrushTextSecondary;
            _clockDateText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_clockDateText, 0);
            row.Children.Add(_clockDateText);

            _syncStatusBtn = CreateTextLinkButton("未同步", "点击立即同步至云端");
            _syncStatusBtn.FontSize = 10.5;
            _syncStatusBtn.Padding = new Thickness(6, 1, 6, 1);
            _syncStatusBtn.Margin = new Thickness(0, 0, 8, 0);
            _syncStatusBtn.Background = BrushMicroPillBg;
            _syncStatusBtn.Template = CreateFlatButtonTemplate(new CornerRadius(6));
            _syncStatusBtn.Visibility = _config.SyncEnabled && !string.IsNullOrEmpty(_config.SyncToken)
                ? Visibility.Visible
                : Visibility.Collapsed;
            _syncStatusBtn.Click += delegate { TriggerCloudSync(); };
            Grid.SetColumn(_syncStatusBtn, 1);
            row.Children.Add(_syncStatusBtn);

            _clockTimeText = new TextBlock();
            _clockTimeText.FontSize = 13;
            _clockTimeText.FontWeight = FontWeights.Normal;
            _clockTimeText.Foreground = BrushTextPrimary;
            _clockTimeText.FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI");
            _clockTimeText.VerticalAlignment = VerticalAlignment.Center;
            _clockTimeText.HorizontalAlignment = HorizontalAlignment.Right;
            System.Windows.Documents.Typography.SetNumeralAlignment(_clockTimeText, FontNumeralAlignment.Tabular);
            Grid.SetColumn(_clockTimeText, 2);
            row.Children.Add(_clockTimeText);

            pill.Child = row;
            return pill;
        }

        private void UpdateClockText()
        {
            DateTime now = DateTime.Now;
            string dateStr = string.Format("{0:yyyy年M月d日} {1}", now, WeekdayNames[(int)now.DayOfWeek]);
            string timeStr = now.ToString("HH:mm:ss");

            if (_clockDateText.Text != dateStr)
            {
                _clockDateText.Text = dateStr;
            }
            if (_clockTimeText.Text != timeStr)
            {
                _clockTimeText.Text = timeStr;
            }
            if (now.Date != _lastRenderDate)
            {
                _lastRenderDate = now.Date;
                RefreshTodoList();
            }
        }

        /* 装饰线与 GridSplitter 必须作为 parent 的直接子元素，才能正确调整相邻行列 */
        private void AddHorizontalSplitter(Grid parent, int row)
        {
            Grid visual = new Grid();
            visual.Height = 12;
            visual.IsHitTestVisible = false;

            Border line = new Border();
            line.Height = 1;
            line.Background = BrushDividerLine;
            line.VerticalAlignment = VerticalAlignment.Center;
            line.Margin = new Thickness(4, 0, 4, 0);
            visual.Children.Add(line);

            Border grip = new Border();
            grip.Width = 30;
            grip.Height = 3;
            grip.CornerRadius = new CornerRadius(1.5);
            grip.Background = CreateBrush(145, 255, 255, 255);
            grip.BorderBrush = CreateBrush(72, 110, 84, 62);
            grip.BorderThickness = new Thickness(0.5);
            grip.HorizontalAlignment = HorizontalAlignment.Center;
            grip.VerticalAlignment = VerticalAlignment.Center;
            visual.Children.Add(grip);

            Grid.SetRow(visual, row);
            parent.Children.Add(visual);

            GridSplitter splitter = new GridSplitter();
            splitter.Height = 12;
            splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            splitter.VerticalAlignment = VerticalAlignment.Center;
            splitter.Background = BrushTransparent;
            splitter.ResizeDirection = GridResizeDirection.Rows;
            splitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
            splitter.ShowsPreview = false;
            splitter.DragCompleted += delegate { ScheduleConfigSave(); };
            Grid.SetRow(splitter, row);
            parent.Children.Add(splitter);
        }

        private void AddVerticalSplitter(Grid parent, int col)
        {
            Grid visual = new Grid();
            visual.Width = 14;
            visual.IsHitTestVisible = false;

            Border line = new Border();
            line.Width = 1;
            line.Background = BrushVerticalDividerLine;
            line.HorizontalAlignment = HorizontalAlignment.Center;
            line.Margin = new Thickness(0, 4, 0, 4);
            visual.Children.Add(line);

            Border grip = new Border();
            grip.Width = 3;
            grip.Height = 30;
            grip.CornerRadius = new CornerRadius(1.5);
            grip.Background = CreateBrush(145, 255, 255, 255);
            grip.BorderBrush = CreateBrush(72, 110, 84, 62);
            grip.BorderThickness = new Thickness(0.5);
            grip.HorizontalAlignment = HorizontalAlignment.Center;
            grip.VerticalAlignment = VerticalAlignment.Center;
            visual.Children.Add(grip);

            Grid.SetColumn(visual, col);
            parent.Children.Add(visual);

            GridSplitter splitter = new GridSplitter();
            splitter.Width = 14;
            splitter.HorizontalAlignment = HorizontalAlignment.Center;
            splitter.VerticalAlignment = VerticalAlignment.Stretch;
            splitter.Background = BrushTransparent;
            splitter.ResizeDirection = GridResizeDirection.Columns;
            splitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
            splitter.ShowsPreview = false;
            splitter.DragCompleted += delegate { ScheduleConfigSave(); };
            Grid.SetColumn(splitter, col);
            parent.Children.Add(splitter);
        }

        private UIElement BuildTodoCard()
        {
            Border card = CreateSectionCard();
            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 6);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;
            titleRow.VerticalAlignment = VerticalAlignment.Center;

            TextBlock title = CreateSectionTitle("待办");
            titleRow.Children.Add(title);

            _todoCountText = new TextBlock();
            _todoCountText.FontSize = 11;
            _todoCountText.FontWeight = FontWeights.Normal;
            _todoCountText.Foreground = BrushTextSecondary;
            Border todoCountPill = CreateMicroPill(new Thickness(6, 1, 6, 1), new Thickness(6, 0, 0, 0));
            todoCountPill.Child = _todoCountText;
            titleRow.Children.Add(todoCountPill);

            Border todoTitlePill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(9, 3, 7, 3), BrushGlassPill, false);
            todoTitlePill.HorizontalAlignment = HorizontalAlignment.Left;
            todoTitlePill.Child = titleRow;
            Grid.SetColumn(todoTitlePill, 0);
            header.Children.Add(todoTitlePill);

            Button clearBtn = CreateTextLinkButton("清已完成", "删除所有已勾选的待办");
            clearBtn.Click += delegate
            {
                bool any = false;
                foreach (TodoItem t in _todos)
                {
                    if (t.Done && !t.Deleted)
                    {
                        t.Deleted = true;
                        t.Touch();
                        any = true;
                    }
                }
                if (any)
                {
                    _store.SaveTodos(_todos);
                    RefreshTodoList();
                    ScheduleSync();
                }
            };
            Border clearPill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(4, 2, 4, 2), BrushGlassPill, false);
            clearPill.Child = clearBtn;
            Grid.SetColumn(clearPill, 1);
            header.Children.Add(clearPill);

            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            Border inputWrap = CreateLiquidGlassBox(new CornerRadius(10), new Thickness(10, 6, 8, 6), BrushGlassChip, true);
            inputWrap.Margin = new Thickness(0, 0, 0, 7);

            Grid inputGrid = new Grid();
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid textWrap = new Grid();
            TextBlock placeholder = new TextBlock();
            placeholder.Text = "回车添加待办...";
            placeholder.FontSize = 13;
            placeholder.FontWeight = FontWeights.Normal;
            placeholder.Foreground = BrushTextMuted;
            placeholder.IsHitTestVisible = false;
            placeholder.VerticalAlignment = VerticalAlignment.Center;

            _todoInput = new TextBox();
            _todoInput.Background = BrushTransparent;
            _todoInput.BorderThickness = new Thickness(0);
            _todoInput.Foreground = BrushTextPrimary;
            _todoInput.CaretBrush = BrushTextPrimary;
            _todoInput.FontSize = 13;
            _todoInput.FontWeight = FontWeights.Normal;
            _todoInput.VerticalContentAlignment = VerticalAlignment.Center;
            _todoInput.TextChanged += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(_todoInput.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _todoInput.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    string rawText = _todoInput.Text.Trim();
                    if (!string.IsNullOrEmpty(rawText))
                    {
                        string cleanText = rawText;
                        string dueDate = _pendingDueDate;
                        if (string.IsNullOrEmpty(dueDate))
                        {
                            string parsedText;
                            string parsedDue;
                            if (TodoItem.TryExtractInlineDate(rawText, out parsedText, out parsedDue))
                            {
                                cleanText = parsedText;
                                dueDate = parsedDue;
                            }
                        }

                        TodoItem item = new TodoItem();
                        item.Text = cleanText;
                        item.DueDate = dueDate;
                        _todos.Add(item);
                        _store.SaveTodos(_todos);
                        _todoInput.Text = string.Empty;
                        _pendingDueDate = null;
                        UpdatePendingDateButton();
                        RefreshTodoList();
                        ScheduleSync();
                        if (string.IsNullOrEmpty(dueDate) && _todoAnytimeScroller != null)
                        {
                            _todoAnytimeScroller.ScrollToTop();
                        }
                    }
                    e.Handled = true;
                }
            };

            textWrap.Children.Add(placeholder);
            textWrap.Children.Add(_todoInput);
            Grid.SetColumn(textWrap, 0);
            inputGrid.Children.Add(textWrap);

            _newTodoDateBtn = CreateTextLinkButton("日期", "设置截止日期（也支持末尾输入 @3d 或 @1/15）");
            _newTodoDateBtn.FontSize = 11.5;
            _newTodoDateBtn.Background = BrushMicroPillBg;
            _newTodoDateBtn.Padding = new Thickness(7, 2, 7, 2);
            _newTodoDateBtn.Margin = new Thickness(6, 0, 0, 0);
            _newTodoDateBtn.Template = CreateFlatButtonTemplate(new CornerRadius(7));
            _newTodoDateBtn.Click += delegate
            {
                OpenDatePopup(null, _newTodoDateBtn);
            };
            Grid.SetColumn(_newTodoDateBtn, 1);
            inputGrid.Children.Add(_newTodoDateBtn);

            SetGlassChild(inputWrap, inputGrid);
            Grid.SetRow(inputWrap, 1);
            grid.Children.Add(inputWrap);

            Grid splitGrid = new Grid();
            _todoDdlRow = new RowDefinition { Height = new GridLength(_config.TodoDdlRowRatio, GridUnitType.Star), MinHeight = 76 };
            _todoAnytimeRow = new RowDefinition { Height = new GridLength(_config.TodoAnytimeRowRatio, GridUnitType.Star), MinHeight = 68 };
            splitGrid.RowDefinitions.Add(_todoDdlRow);
            splitGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            splitGrid.RowDefinitions.Add(_todoAnytimeRow);

            ScrollViewer ddlScroller;
            UIElement ddlCol = BuildTodoColumn("DDL", "暂无 DDL", out _todoDdlCountText, out _todoDdlPanel, out _todoDdlEmptyPill, out ddlScroller);
            Grid.SetRow(ddlCol, 0);
            splitGrid.Children.Add(ddlCol);

            AddHorizontalSplitter(splitGrid, 1);

            UIElement anytimeCol = BuildTodoColumn("RightNow", "暂无 RightNow", out _todoAnytimeCountText, out _todoAnytimePanel, out _todoAnytimeEmptyPill, out _todoAnytimeScroller);
            Grid.SetRow(anytimeCol, 2);
            splitGrid.Children.Add(anytimeCol);

            Grid.SetRow(splitGrid, 2);
            grid.Children.Add(splitGrid);

            card.Child = grid;
            return card;
        }

        private UIElement BuildTodoColumn(string label, string emptyHint, out TextBlock countText, out StackPanel listPanel, out Border emptyPill, out ScrollViewer scroller)
        {
            Grid col = new Grid();
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel subRow = new StackPanel();
            subRow.Orientation = Orientation.Horizontal;
            subRow.VerticalAlignment = VerticalAlignment.Center;

            TextBlock subLabel = new TextBlock();
            subLabel.Text = label;
            subLabel.FontSize = 11.5;
            subLabel.FontWeight = FontWeights.Bold;
            subLabel.Foreground = BrushTextSecondary;
            subRow.Children.Add(subLabel);

            countText = new TextBlock();
            countText.FontSize = 10.5;
            countText.FontWeight = FontWeights.Normal;
            countText.Foreground = BrushTextSecondary;
            Border subCountPill = CreateMicroPill(new Thickness(5, 0.5, 5, 0.5), new Thickness(5, 0, 0, 0));
            subCountPill.Child = countText;
            subRow.Children.Add(subCountPill);

            Border subPill = CreateLiquidGlassBox(new CornerRadius(9), new Thickness(8, 2, 6, 2), BrushGlassPill, false);
            subPill.HorizontalAlignment = HorizontalAlignment.Left;
            subPill.Margin = new Thickness(0, 0, 0, 4);
            subPill.Child = subRow;
            Grid.SetRow(subPill, 0);
            col.Children.Add(subPill);

            Grid body = new Grid();
            TextBlock hintTxt = new TextBlock();
            hintTxt.Text = emptyHint;
            hintTxt.FontSize = 11.5;
            hintTxt.FontWeight = FontWeights.Normal;
            hintTxt.Foreground = BrushTextMuted;

            emptyPill = CreateLiquidGlassBox(new CornerRadius(9), new Thickness(10, 5, 10, 5), BrushGlassPill, false);
            emptyPill.HorizontalAlignment = HorizontalAlignment.Center;
            emptyPill.VerticalAlignment = VerticalAlignment.Center;
            emptyPill.Child = hintTxt;
            body.Children.Add(emptyPill);

            scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            listPanel = new StackPanel();
            scroller.Content = listPanel;
            body.Children.Add(scroller);

            Grid.SetRow(body, 1);
            col.Children.Add(body);
            return col;
        }

        private UIElement BuildNotesCard()
        {
            Border card = CreateSectionCard();
            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 6);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;
            titleRow.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(CreateSectionTitle("思路"));

            _notesStatusText = new TextBlock();
            _notesStatusText.Text = "已保存";
            _notesStatusText.FontSize = 11;
            _notesStatusText.FontWeight = FontWeights.Normal;
            _notesStatusText.Foreground = BrushTextSecondary;
            Border notesStatusPill = CreateMicroPill(new Thickness(6, 1, 6, 1), new Thickness(6, 0, 0, 0));
            notesStatusPill.Child = _notesStatusText;
            titleRow.Children.Add(notesStatusPill);

            Border notesTitlePill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(9, 3, 7, 3), BrushGlassPill, false);
            notesTitlePill.HorizontalAlignment = HorizontalAlignment.Left;
            notesTitlePill.Child = titleRow;
            Grid.SetColumn(notesTitlePill, 0);
            header.Children.Add(notesTitlePill);

            StackPanel rightControls = new StackPanel();
            rightControls.Orientation = Orientation.Horizontal;
            rightControls.VerticalAlignment = VerticalAlignment.Center;

            Border segPill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(3, 2, 3, 2), BrushGlassPill, false);
            segPill.Margin = new Thickness(0, 0, 5, 0);
            segPill.PreviewMouseWheel += delegate (object s, MouseWheelEventArgs e)
            {
                int curIdx = Array.IndexOf(DataStore.NoteTabs, _config.ActiveNoteTab);
                if (curIdx < 0) curIdx = 0;
                int nextIdx = e.Delta > 0 ? curIdx - 1 : curIdx + 1;
                if (nextIdx >= 0 && nextIdx < DataStore.NoteTabs.Length)
                {
                    SwitchNoteTab(DataStore.NoteTabs[nextIdx], true);
                }
                e.Handled = true;
            };

            Grid segGrid = new Grid();
            segGrid.Height = 20;
            for (int i = 0; i < DataStore.NoteTabs.Length; i++)
            {
                segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NoteTabSlotWidth) });
            }

            _noteTabThumbTransform = new TranslateTransform(0, 0);
            Border noteTabThumb = new Border();
            noteTabThumb.Width = NoteTabSlotWidth;
            noteTabThumb.Height = 20;
            noteTabThumb.HorizontalAlignment = HorizontalAlignment.Left;
            noteTabThumb.CornerRadius = new CornerRadius(8);
            noteTabThumb.Background = CreateBrush(46, 148, 98, 56);
            noteTabThumb.BorderThickness = new Thickness(0.8);
            noteTabThumb.BorderBrush = CreateBrush(115, 148, 98, 56);
            noteTabThumb.RenderTransform = _noteTabThumbTransform;
            Grid.SetColumnSpan(noteTabThumb, DataStore.NoteTabs.Length);
            segGrid.Children.Add(noteTabThumb);

            _noteTabLabels = new TextBlock[DataStore.NoteTabs.Length];
            for (int i = 0; i < DataStore.NoteTabs.Length; i++)
            {
                string capturedTab = DataStore.NoteTabs[i];
                Border slot = new Border();
                slot.Background = BrushTransparent;
                slot.Cursor = Cursors.Hand;
                slot.ToolTip = string.Format("切换至 {0}.md", capturedTab);
                slot.MouseLeftButtonUp += delegate { SwitchNoteTab(capturedTab, true); };

                TextBlock label = new TextBlock();
                label.Text = capturedTab;
                label.FontSize = 11;
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                _noteTabLabels[i] = label;

                slot.Child = label;
                Grid.SetColumn(slot, i);
                segGrid.Children.Add(slot);
            }

            segPill.Child = segGrid;
            rightControls.Children.Add(segPill);

            _openMdBtn = CreateTextLinkButton("打开 .md", "用默认编辑器打开当前 .md");
            _openMdBtn.Click += delegate
            {
                FlushNotes();
                OpenPath(_store.GetNotePath(_config.ActiveNoteTab));
            };
            Border openMdPill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(4, 2, 4, 2), BrushGlassPill, false);
            openMdPill.Child = _openMdBtn;
            rightControls.Children.Add(openMdPill);

            Grid.SetColumn(rightControls, 1);
            header.Children.Add(rightControls);

            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            Grid notesLayer = new Grid();
            _notesHost = new Border();
            _notesHost.CornerRadius = new CornerRadius(10);
            _notesHost.Padding = new Thickness(10, 8, 10, 8);
            _notesHost.BorderThickness = new Thickness(1);
            _notesHost.Background = BrushTransparent;
            _notesHost.BorderBrush = BrushTransparent;

            _notesBox = new TextBox();
            _notesBox.AcceptsReturn = true;
            _notesBox.TextWrapping = TextWrapping.Wrap;
            _notesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _notesBox.Background = BrushTransparent;
            _notesBox.BorderThickness = new Thickness(0);
            _notesBox.Foreground = BrushTextPrimary;
            _notesBox.CaretBrush = BrushTextPrimary;
            _notesBox.FontSize = 13.5;
            _notesBox.FontWeight = FontWeights.Normal;
            _notesBox.Padding = new Thickness(2);
            _notesBox.GotKeyboardFocus += delegate { UpdateNotesBackdrop(); };
            _notesBox.LostKeyboardFocus += delegate { UpdateNotesBackdrop(); };
            _notesBox.TextChanged += delegate
            {
                UpdateNotesBackdrop();
                if (_suppressNoteSave)
                {
                    return;
                }
                _notesStatusText.Text = "保存中...";
                _notesSaveTimer.Stop();
                _notesSaveTimer.Start();
            };

            _notesHost.Child = _notesBox;
            notesLayer.Children.Add(_notesHost);

            TextBlock notesHintText = new TextBlock();
            notesHintText.Text = "点击记录思路或临时草稿...";
            notesHintText.FontSize = 12;
            notesHintText.Foreground = BrushTextSecondary;

            _notesHintPill = CreateLiquidGlassBox(new CornerRadius(10), new Thickness(12, 6, 12, 6), BrushGlassPill, false);
            _notesHintPill.HorizontalAlignment = HorizontalAlignment.Left;
            _notesHintPill.VerticalAlignment = VerticalAlignment.Top;
            _notesHintPill.Margin = new Thickness(2, 2, 0, 0);
            _notesHintPill.Cursor = Cursors.IBeam;
            _notesHintPill.Child = notesHintText;
            _notesHintPill.MouseLeftButtonUp += delegate { _notesBox.Focus(); };
            notesLayer.Children.Add(_notesHintPill);

            Grid.SetRow(notesLayer, 1);
            grid.Children.Add(notesLayer);

            card.Child = grid;
            return card;
        }

        private UIElement BuildInboxCard()
        {
            _inboxCard = CreateSectionCard();
            _inboxCard.AllowDrop = true;
            _inboxCard.Focusable = true;
            _inboxCard.FocusVisualStyle = null;
            _inboxCard.PreviewMouseLeftButtonDown += delegate
            {
                if (!_inboxCard.IsKeyboardFocusWithin)
                {
                    _inboxCard.Focus();
                }
            };
            _inboxCard.DragEnter += OnInboxDragOver;
            _inboxCard.DragOver += OnInboxDragOver;
            _inboxCard.DragLeave += delegate
            {
                _inboxCard.BorderThickness = new Thickness(0);
                _inboxCard.BorderBrush = BrushTransparent;
            };
            _inboxCard.Drop += OnInboxDrop;

            ContextMenu cardMenu = new ContextMenu();
            MenuItem pasteCardMi = new MenuItem();
            pasteCardMi.Header = "粘贴到待处理文件 (Ctrl+V)";
            pasteCardMi.Click += delegate { PasteToInbox(true); };
            cardMenu.Items.Add(pasteCardMi);

            MenuItem openCardDirMi = new MenuItem();
            openCardDirMi.Header = "打开 inbox 目录";
            openCardDirMi.Click += delegate { OpenPath(_store.InboxDir); };
            cardMenu.Items.Add(openCardDirMi);
            _inboxCard.ContextMenu = cardMenu;

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 6);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;
            titleRow.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(CreateSectionTitle("待处理文件"));

            _inboxCountText = new TextBlock();
            _inboxCountText.FontSize = 11;
            _inboxCountText.FontWeight = FontWeights.Normal;
            _inboxCountText.Foreground = BrushTextSecondary;
            Border inboxCountPill = CreateMicroPill(new Thickness(6, 1, 6, 1), new Thickness(6, 0, 0, 0));
            inboxCountPill.Child = _inboxCountText;
            titleRow.Children.Add(inboxCountPill);

            Border inboxTitlePill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(9, 3, 7, 3), BrushGlassPill, false);
            inboxTitlePill.HorizontalAlignment = HorizontalAlignment.Left;
            inboxTitlePill.Child = titleRow;
            Grid.SetColumn(inboxTitlePill, 0);
            header.Children.Add(inboxTitlePill);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.VerticalAlignment = VerticalAlignment.Center;

            Button pasteBtn = CreateTextLinkButton("粘贴", "粘贴剪贴板中的文件、图片或文本 (Ctrl+V)");
            pasteBtn.Margin = new Thickness(0, 0, 2, 0);
            pasteBtn.Click += delegate { PasteToInbox(true); };
            actions.Children.Add(pasteBtn);

            _dropModeBadge = new Border();
            _dropModeBadge.CornerRadius = new CornerRadius(7);
            _dropModeBadge.Background = BrushMicroPillBg;
            _dropModeBadge.Padding = new Thickness(7, 1.5, 7, 1.5);
            _dropModeBadge.Margin = new Thickness(0, 0, 3, 0);
            _dropModeBadge.Cursor = Cursors.Hand;
            _dropModeBadge.ToolTip = "点击切换拖入默认方式（按住 Ctrl 可临时反转）";

            _dropModeText = new TextBlock();
            _dropModeText.FontSize = 11;
            _dropModeText.FontWeight = FontWeights.Normal;
            _dropModeText.Foreground = BrushTextSecondary;
            _dropModeBadge.Child = _dropModeText;
            _dropModeBadge.MouseLeftButtonUp += delegate
            {
                _config.DropMode = _config.DropMode == "move" ? "copy" : "move";
                UpdateDropModeVisual();
                SaveCurrentConfig();
            };
            actions.Children.Add(_dropModeBadge);

            Button openDirBtn = CreateTextLinkButton("打开目录", "打开 data\\inbox 文件夹");
            openDirBtn.Click += delegate { OpenPath(_store.InboxDir); };
            actions.Children.Add(openDirBtn);

            Border actionsPill = CreateLiquidGlassBox(new CornerRadius(11), new Thickness(4, 2, 4, 2), BrushGlassPill, false);
            actionsPill.Child = actions;
            Grid.SetColumn(actionsPill, 1);
            header.Children.Add(actionsPill);

            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            Grid body = new Grid();
            _inboxEmptyText = new TextBlock();
            _inboxEmptyText.FontSize = 12;
            _inboxEmptyText.FontWeight = FontWeights.Normal;
            _inboxEmptyText.Foreground = BrushTextSecondary;
            _inboxEmptyText.TextWrapping = TextWrapping.Wrap;
            _inboxEmptyText.TextAlignment = TextAlignment.Center;

            _inboxEmptyPill = CreateLiquidGlassBox(new CornerRadius(12), new Thickness(16, 10, 16, 10), BrushGlassPill, true);
            _inboxEmptyPill.HorizontalAlignment = HorizontalAlignment.Center;
            _inboxEmptyPill.VerticalAlignment = VerticalAlignment.Center;
            SetGlassChild(_inboxEmptyPill, _inboxEmptyText);
            body.Children.Add(_inboxEmptyPill);

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _inboxListPanel = new StackPanel();
            scroller.Content = _inboxListPanel;
            body.Children.Add(scroller);

            Grid.SetRow(body, 1);
            grid.Children.Add(body);

            _inboxStatusText = new TextBlock();
            _inboxStatusText.FontSize = 11.5;
            _inboxStatusText.FontWeight = FontWeights.Normal;
            _inboxStatusText.Foreground = BrushAccent;
            _inboxStatusText.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(_inboxStatusText, 2);
            grid.Children.Add(_inboxStatusText);

            _inboxCard.Child = grid;
            return _inboxCard;
        }

        private void BuildTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Text = "JustFrame-DeskTray - Alt+Q 切换置顶";
            _trayIcon.Icon = CreateTrayIconBitmap();
            _trayIcon.Visible = true;

            _trayIcon.MouseClick += delegate (object sender, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!IsVisible)
                        {
                            Show();
                        }
                        SetTopmostMode(true);
                    }));
                }
            };

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();

            Forms.ToolStripMenuItem showTop = new Forms.ToolStripMenuItem("呼出置顶 (Alt+Q)");
            showTop.Click += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!IsVisible) Show();
                    SetTopmostMode(true);
                }));
            };
            menu.Items.Add(showTop);

            Forms.ToolStripMenuItem toDesk = new Forms.ToolStripMenuItem("贴回壁纸");
            toDesk.Click += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!IsVisible) Show();
                    SetTopmostMode(false);
                }));
            };
            menu.Items.Add(toDesk);

            Forms.ToolStripMenuItem openData = new Forms.ToolStripMenuItem("打开数据目录");
            openData.Click += delegate { OpenPath(_store.DataDir); };
            menu.Items.Add(openData);

            Forms.ToolStripMenuItem syncNow = new Forms.ToolStripMenuItem("立即同步云端");
            syncNow.Click += delegate
            {
                Dispatcher.BeginInvoke(new Action(TriggerCloudSync));
            };
            menu.Items.Add(syncNow);

            Forms.ToolStripMenuItem openWeb = new Forms.ToolStripMenuItem("打开手机端页面");
            openWeb.Click += delegate { OpenPath("https://tray.justframe.dev"); };
            menu.Items.Add(openWeb);

            menu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem autoStart = new Forms.ToolStripMenuItem("开机自启");
            autoStart.CheckOnClick = false;
            autoStart.Click += delegate
            {
                bool next = !NativeMethods.IsAutoStartEnabled();
                NativeMethods.SetAutoStart(next, Process.GetCurrentProcess().MainModule.FileName);
                autoStart.Checked = next;
            };
            menu.Opening += delegate
            {
                autoStart.Checked = NativeMethods.IsAutoStartEnabled();
            };
            menu.Items.Add(autoStart);

            menu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("退出");
            exitItem.Click += delegate
            {
                Dispatcher.BeginInvoke(new Action(ExitApplication));
            };
            menu.Items.Add(exitItem);

            _trayIcon.ContextMenuStrip = menu;
        }

        private void InitInboxWatcher()
        {
            _inboxWatcher = new FileSystemWatcher(_store.InboxDir);
            _inboxWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite;
            _inboxWatcher.IncludeSubdirectories = false;
            FileSystemEventHandler handler = delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _inboxRefreshTimer.Stop();
                    _inboxRefreshTimer.Start();
                }));
            };
            RenamedEventHandler renHandler = delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _inboxRefreshTimer.Stop();
                    _inboxRefreshTimer.Start();
                }));
            };
            _inboxWatcher.Created += handler;
            _inboxWatcher.Deleted += handler;
            _inboxWatcher.Changed += handler;
            _inboxWatcher.Renamed += renHandler;
            _inboxWatcher.EnableRaisingEvents = true;
        }

        private void LoadInitialData()
        {
            _suppressNoteSave = true;
            _notesBox.Text = _store.LoadNotes(_config.ActiveNoteTab);
            _suppressNoteSave = false;
            UpdateNotesBackdrop();
            int activeNoteIdx = Array.IndexOf(DataStore.NoteTabs, _config.ActiveNoteTab);
            UpdateNoteTabVisuals(activeNoteIdx >= 0 ? activeNoteIdx : 0, false);
            if (_openMdBtn != null)
            {
                _openMdBtn.ToolTip = string.Format("用默认编辑器打开 {0}.md", _config.ActiveNoteTab);
            }

            RefreshTodoList();
            RefreshInboxList();
            UpdateDropModeVisual();
            UpdateClockText();
            _clockTimer.Start();
            if (_config.SyncEnabled && !string.IsNullOrEmpty(_config.SyncToken))
            {
                _syncTimer.Start();
                TriggerCloudSync();
            }
        }

        private void BuildDatePopup()
        {
            _datePopup = new Popup();
            _datePopup.StaysOpen = false;
            _datePopup.AllowsTransparency = true;
            _datePopup.Placement = PlacementMode.Bottom;
            _datePopup.VerticalOffset = 4;

            _datePopupFrame = CreateLiquidGlassBox(new CornerRadius(14), new Thickness(12, 10, 12, 12), BrushGlassPopup, true);
            _datePopupFrame.Width = 248;
            _datePopupFrame.UseLayoutRounding = true;
            _datePopupFrame.SnapsToDevicePixels = true;

            StackPanel stack = new StackPanel();

            StackPanel quickRow = new StackPanel();
            quickRow.Orientation = Orientation.Horizontal;
            quickRow.HorizontalAlignment = HorizontalAlignment.Center;

            quickRow.Children.Add(CreateQuickDateButton("今天", 0));
            quickRow.Children.Add(CreateQuickDateButton("明天", 1));
            quickRow.Children.Add(CreateQuickDateButton("+3天", 3));
            quickRow.Children.Add(CreateQuickDateButton("+7天", 7));

            Button clearDateBtn = CreateTextLinkButton("清除", "移除截止日期");
            clearDateBtn.Foreground = BrushDueOverdue;
            clearDateBtn.Margin = new Thickness(4, 0, 0, 0);
            clearDateBtn.Click += delegate { ApplySelectedDueDate(null); };
            quickRow.Children.Add(clearDateBtn);

            stack.Children.Add(quickRow);

            Border divider = new Border();
            divider.Height = 1;
            divider.Background = BrushDividerLine;
            divider.Margin = new Thickness(0, 6, 0, 7);
            stack.Children.Add(divider);

            Grid navRow = new Grid();
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button prevBtn = CreateIconButton("‹", "上个月");
            prevBtn.FontSize = 15;
            prevBtn.Click += delegate
            {
                _calDisplayMonth = _calDisplayMonth.AddMonths(-1);
                RenderCalendarDays();
            };
            Grid.SetColumn(prevBtn, 0);
            navRow.Children.Add(prevBtn);

            _calMonthText = new TextBlock();
            _calMonthText.FontSize = 12.5;
            _calMonthText.FontWeight = FontWeights.Bold;
            _calMonthText.Foreground = BrushTextPrimary;
            _calMonthText.HorizontalAlignment = HorizontalAlignment.Center;
            _calMonthText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_calMonthText, 1);
            navRow.Children.Add(_calMonthText);

            Button nextBtn = CreateIconButton("›", "下个月");
            nextBtn.FontSize = 15;
            nextBtn.Click += delegate
            {
                _calDisplayMonth = _calDisplayMonth.AddMonths(1);
                RenderCalendarDays();
            };
            Grid.SetColumn(nextBtn, 2);
            navRow.Children.Add(nextBtn);

            stack.Children.Add(navRow);

            UniformGrid weekHeader = new UniformGrid();
            weekHeader.Columns = 7;
            weekHeader.Margin = new Thickness(0, 4, 0, 2);
            string[] weekNames = new string[] { "一", "二", "三", "四", "五", "六", "日" };
            foreach (string wn in weekNames)
            {
                TextBlock wtb = new TextBlock();
                wtb.Text = wn;
                wtb.FontSize = 11;
                wtb.Foreground = BrushTextMuted;
                wtb.HorizontalAlignment = HorizontalAlignment.Center;
                wtb.VerticalAlignment = VerticalAlignment.Center;
                weekHeader.Children.Add(wtb);
            }
            stack.Children.Add(weekHeader);

            _calDaysGrid = new UniformGrid();
            _calDaysGrid.Columns = 7;
            _calDaysGrid.Rows = 6;
            stack.Children.Add(_calDaysGrid);

            SetGlassChild(_datePopupFrame, stack);
            _datePopup.Child = _datePopupFrame;
        }

        private void RenderCalendarDays()
        {
            DateTime first = new DateTime(_calDisplayMonth.Year, _calDisplayMonth.Month, 1);
            _calMonthText.Text = string.Format("{0}年{1}月", first.Year, first.Month);

            int offset = ((int)first.DayOfWeek + 6) % 7;
            DateTime today = DateTime.Today;
            System.Windows.Media.Brush otherMonthBrush = CreateBrush(115, 132, 108, 88);

            _calDaysGrid.Children.Clear();
            for (int i = 0; i < 42; i++)
            {
                DateTime day = first.AddDays(i - offset);
                bool isCurrentMonth = day.Month == first.Month;
                bool isToday = day == today;
                bool isSelected = _calSelectedDate.HasValue && day == _calSelectedDate.Value.Date;

                Border cell = new Border();
                cell.Height = 27;
                cell.CornerRadius = new CornerRadius(7);
                cell.Margin = new Thickness(1);
                cell.Cursor = Cursors.Hand;

                TextBlock label = new TextBlock();
                label.Text = day.Day.ToString();
                label.FontSize = 11.5;
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;

                if (isSelected)
                {
                    cell.Background = BrushAccent;
                    label.Foreground = System.Windows.Media.Brushes.White;
                    label.FontWeight = FontWeights.Bold;
                }
                else if (isToday)
                {
                    cell.Background = BrushTransparent;
                    cell.BorderThickness = new Thickness(1);
                    cell.BorderBrush = BrushAccent;
                    label.Foreground = BrushAccent;
                    label.FontWeight = FontWeights.Bold;
                }
                else
                {
                    cell.Background = BrushTransparent;
                    label.Foreground = isCurrentMonth ? BrushTextPrimary : otherMonthBrush;
                    label.FontWeight = FontWeights.Normal;
                }

                if (!isSelected)
                {
                    cell.MouseEnter += delegate { cell.Background = BrushHoverBg; };
                    cell.MouseLeave += delegate { cell.Background = BrushTransparent; };
                }

                DateTime picked = day;
                cell.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
                {
                    ApplySelectedDueDate(picked.ToString("yyyy-MM-dd"));
                    e.Handled = true;
                };

                cell.Child = label;
                _calDaysGrid.Children.Add(cell);
            }
        }

        private Button CreateQuickDateButton(string label, int offsetDays)
        {
            Button btn = CreateTextLinkButton(label, string.Format("设为 {0}", DateTime.Today.AddDays(offsetDays).ToString("yyyy-MM-dd")));
            btn.Foreground = BrushTextSecondary;
            btn.Padding = new Thickness(6, 2, 6, 2);
            btn.Margin = new Thickness(1, 0, 1, 0);
            btn.Click += delegate
            {
                ApplySelectedDueDate(DateTime.Today.AddDays(offsetDays).ToString("yyyy-MM-dd"));
            };
            return btn;
        }

        private void OpenDatePopup(TodoItem targetTodo, UIElement anchor)
        {
            _datePopupTargetTodo = targetTodo;
            string current = targetTodo != null ? targetTodo.DueDate : _pendingDueDate;

            DateTime dt;
            if (TodoItem.TryParseDueDate(current, out dt))
            {
                _calSelectedDate = dt;
                _calDisplayMonth = new DateTime(dt.Year, dt.Month, 1);
            }
            else
            {
                _calSelectedDate = null;
                _calDisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            }

            UpdatePopupBackdrop();
            RenderCalendarDays();
            _datePopup.PlacementTarget = anchor;
            _datePopup.IsOpen = true;
        }

        private void UpdatePopupBackdrop()
        {
            if (_datePopupFrame != null)
            {
                _datePopupFrame.Background = BrushGlassPopup;
            }
        }

        private void ApplySelectedDueDate(string dueDate)
        {
            _datePopup.IsOpen = false;
            if (_datePopupTargetTodo != null)
            {
                _datePopupTargetTodo.DueDate = dueDate;
                _datePopupTargetTodo.Touch();
                _datePopupTargetTodo = null;
                _store.SaveTodos(_todos);
                RefreshTodoList();
                ScheduleSync();
                return;
            }
            _pendingDueDate = dueDate;
            UpdatePendingDateButton();
        }

        private void UpdatePendingDateButton()
        {
            DateTime dt;
            if (TodoItem.TryParseDueDate(_pendingDueDate, out dt))
            {
                _newTodoDateBtn.Content = dt.ToString("MM/dd");
                _newTodoDateBtn.Foreground = BrushAccent;
                _newTodoDateBtn.Background = BrushDateSelectedBg;
                return;
            }
            _newTodoDateBtn.Content = "日期";
            _newTodoDateBtn.Foreground = BrushTextSecondary;
            _newTodoDateBtn.Background = BrushMicroPillBg;
        }

        private void RefreshTodoList()
        {
            _lastRenderDate = DateTime.Today;
            _todoDdlPanel.Children.Clear();
            _todoAnytimePanel.Children.Clear();

            List<TodoItem> ddlItems = new List<TodoItem>();
            List<TodoItem> anytimeItems = new List<TodoItem>();
            foreach (TodoItem t in _todos)
            {
                if (t.Deleted)
                {
                    continue;
                }
                DateTime dt;
                if (TodoItem.TryParseDueDate(t.DueDate, out dt))
                {
                    ddlItems.Add(t);
                }
                else
                {
                    anytimeItems.Add(t);
                }
            }

            ddlItems.Sort(delegate (TodoItem a, TodoItem b)
            {
                int doneCmp = a.Done.CompareTo(b.Done);
                if (doneCmp != 0) return doneCmp;
                int pinCmp = b.Pinned.CompareTo(a.Pinned);
                if (pinCmp != 0) return pinCmp;
                DateTime da, db;
                TodoItem.TryParseDueDate(a.DueDate, out da);
                TodoItem.TryParseDueDate(b.DueDate, out db);
                int dueCmp = da.CompareTo(db);
                if (dueCmp != 0) return dueCmp;
                return CompareCreatedAtDesc(a.CreatedAt, b.CreatedAt);
            });

            anytimeItems.Sort(delegate (TodoItem a, TodoItem b)
            {
                int doneCmp = a.Done.CompareTo(b.Done);
                if (doneCmp != 0) return doneCmp;
                int pinCmp = b.Pinned.CompareTo(a.Pinned);
                if (pinCmp != 0) return pinCmp;
                return CompareCreatedAtDesc(a.CreatedAt, b.CreatedAt);
            });

            int ddlOpen = 0;
            foreach (TodoItem t in ddlItems)
            {
                if (!t.Done) ddlOpen++;
                _todoDdlPanel.Children.Add(BuildTodoRow(t));
            }

            int anytimeOpen = 0;
            foreach (TodoItem t in anytimeItems)
            {
                if (!t.Done) anytimeOpen++;
                _todoAnytimePanel.Children.Add(BuildTodoRow(t));
            }

            _todoDdlCountText.Text = string.Format("{0}", ddlOpen);
            _todoAnytimeCountText.Text = string.Format("{0}", anytimeOpen);
            _todoCountText.Text = string.Format("{0}", ddlOpen + anytimeOpen);
            _todoDdlEmptyPill.Visibility = ddlItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _todoAnytimeEmptyPill.Visibility = anytimeItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static int CompareCreatedAtDesc(string a, string b)
        {
            DateTime ta, tb;
            bool okA = DateTime.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out ta);
            bool okB = DateTime.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out tb);
            if (okA && okB)
            {
                return tb.ToUniversalTime().CompareTo(ta.ToUniversalTime());
            }
            return string.Compare(b, a, StringComparison.Ordinal);
        }

        private UIElement BuildTodoRow(TodoItem item)
        {
            Border row = CreateLiquidGlassBox(new CornerRadius(10), new Thickness(8, 5, 8, 5), BrushGlassChip, true);
            row.Margin = new Thickness(0, 2.5, 0, 2.5);
            row.MouseEnter += delegate { row.Background = BrushGlassChipHover; };
            row.MouseLeave += delegate { row.Background = BrushGlassChip; };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border checkBox = new Border();
            checkBox.Width = 15;
            checkBox.Height = 15;
            checkBox.CornerRadius = new CornerRadius(4.5);
            checkBox.BorderThickness = new Thickness(1);
            checkBox.BorderBrush = item.Done ? BrushAccent : CreateBrush(175, 115, 88, 65);
            checkBox.Background = item.Done ? CreateBrush(225, 148, 98, 56) : BrushTransparent;
            checkBox.Margin = new Thickness(0, 1, 7, 0);
            checkBox.VerticalAlignment = VerticalAlignment.Center;
            checkBox.Cursor = Cursors.Hand;
            if (item.Done)
            {
                TextBlock mark = new TextBlock();
                mark.Text = "✓";
                mark.FontSize = 9.5;
                mark.Foreground = System.Windows.Media.Brushes.White;
                mark.HorizontalAlignment = HorizontalAlignment.Center;
                mark.VerticalAlignment = VerticalAlignment.Center;
                checkBox.Child = mark;
            }
            checkBox.MouseLeftButtonUp += delegate
            {
                item.Done = !item.Done;
                item.Touch();
                _store.SaveTodos(_todos);
                RefreshTodoList();
                ScheduleSync();
            };
            Grid.SetColumn(checkBox, 0);
            grid.Children.Add(checkBox);

            if (_editingTodoId == item.Id)
            {
                TextBox editBox = new TextBox();
                editBox.Text = item.Text;
                editBox.FontSize = 13;
                editBox.FontWeight = FontWeights.Normal;
                editBox.Foreground = BrushTextPrimary;
                editBox.CaretBrush = BrushTextPrimary;
                editBox.Background = BrushInputBg;
                editBox.BorderBrush = BrushAccent;
                editBox.BorderThickness = new Thickness(1);
                editBox.Padding = new Thickness(4, 1, 4, 1);

                bool committed = false;
                Action commit = delegate
                {
                    if (committed) return;
                    committed = true;
                    string next = editBox.Text.Trim();
                    if (!string.IsNullOrEmpty(next))
                    {
                        item.Text = next;
                        item.Touch();
                        _store.SaveTodos(_todos);
                        ScheduleSync();
                    }
                    _editingTodoId = null;
                    RefreshTodoList();
                };

                editBox.KeyDown += delegate (object s, KeyEventArgs e)
                {
                    if (e.Key == Key.Enter)
                    {
                        commit();
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Escape)
                    {
                        committed = true;
                        _editingTodoId = null;
                        RefreshTodoList();
                        e.Handled = true;
                    }
                };
                editBox.LostFocus += delegate { commit(); };
                editBox.Loaded += delegate
                {
                    editBox.Focus();
                    editBox.SelectAll();
                };

                Grid.SetColumn(editBox, 1);
                grid.Children.Add(editBox);
            }
            else
            {
                TextBlock txt = new TextBlock();
                txt.Text = item.Text;
                txt.FontSize = 13;
                txt.FontWeight = FontWeights.Normal;
                txt.TextWrapping = TextWrapping.Wrap;
                txt.VerticalAlignment = VerticalAlignment.Center;
                txt.Foreground = item.Done ? BrushTextMuted : BrushTextPrimary;
                if (item.Done)
                {
                    txt.TextDecorations = TextDecorations.Strikethrough;
                }
                txt.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
                {
                    if (e.ClickCount == 2)
                    {
                        _editingTodoId = item.Id;
                        RefreshTodoList();
                    }
                };
                Grid.SetColumn(txt, 1);
                grid.Children.Add(txt);
            }

            StackPanel rightTags = new StackPanel();
            rightTags.Orientation = Orientation.Horizontal;
            rightTags.VerticalAlignment = VerticalAlignment.Center;

            DateTime dueDt;
            bool hasDue = TodoItem.TryParseDueDate(item.DueDate, out dueDt);
            if (hasDue)
            {
                int diff = (dueDt.Date - DateTime.Today).Days;
                string datePrefix = dueDt.ToString("M.d");
                string badgeText;
                System.Windows.Media.Brush badgeBrush;
                System.Windows.Media.Brush badgeBg;
                FontWeight badgeWeight = FontWeights.Normal;

                if (diff > 1)
                {
                    badgeText = string.Format("{0} 剩{1}天", datePrefix, diff);
                    badgeBrush = item.Done ? BrushTextMuted : BrushDueNormal;
                    badgeBg = BrushDueNormalBg;
                }
                else if (diff == 1)
                {
                    badgeText = string.Format("{0} 剩1天", datePrefix);
                    badgeBrush = item.Done ? BrushTextMuted : BrushDueSoon;
                    badgeBg = item.Done ? BrushDueNormalBg : BrushDueSoonBg;
                    badgeWeight = FontWeights.Bold;
                }
                else if (diff == 0)
                {
                    badgeText = string.Format("{0} 今天", datePrefix);
                    badgeBrush = item.Done ? BrushTextMuted : BrushDueSoon;
                    badgeBg = item.Done ? BrushDueNormalBg : BrushDueSoonBg;
                    badgeWeight = FontWeights.Bold;
                }
                else
                {
                    badgeText = string.Format("{0} 超期{1}天", datePrefix, -diff);
                    badgeBrush = item.Done ? BrushTextMuted : BrushDueOverdue;
                    badgeBg = item.Done ? BrushDueNormalBg : BrushDueOverdueBg;
                    badgeWeight = FontWeights.Bold;
                }

                Border dueBadge = new Border();
                dueBadge.CornerRadius = new CornerRadius(6);
                dueBadge.Padding = new Thickness(5, 1.5, 5, 1.5);
                dueBadge.Margin = new Thickness(5, 0, 0, 0);
                dueBadge.Background = badgeBg;
                dueBadge.Cursor = Cursors.Hand;
                dueBadge.ToolTip = string.Format("截止: {0}（点击修改）", item.DueDate);

                TextBlock dueTxt = new TextBlock();
                dueTxt.Text = badgeText;
                dueTxt.FontSize = 11;
                dueTxt.FontWeight = badgeWeight;
                dueTxt.Foreground = badgeBrush;
                dueBadge.Child = dueTxt;

                dueBadge.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
                {
                    OpenDatePopup(item, dueBadge);
                    e.Handled = true;
                };
                rightTags.Children.Add(dueBadge);
            }

            if (item.Pinned)
            {
                TextBlock pinTag = new TextBlock();
                pinTag.Text = "顶";
                pinTag.FontSize = 9.5;
                pinTag.Foreground = BrushAccent;
                pinTag.Margin = new Thickness(6, 0, 2, 0);
                pinTag.VerticalAlignment = VerticalAlignment.Center;
                rightTags.Children.Add(pinTag);
            }

            Grid.SetColumn(rightTags, 2);
            grid.Children.Add(rightTags);

            ContextMenu menu = new ContextMenu();
            MenuItem dateMi = new MenuItem();
            dateMi.Header = "设置截止日期";
            dateMi.Click += delegate
            {
                OpenDatePopup(item, row);
            };
            menu.Items.Add(dateMi);

            if (hasDue)
            {
                MenuItem clearDateMi = new MenuItem();
                clearDateMi.Header = "清除截止日期（移至 RightNow）";
                clearDateMi.Click += delegate
                {
                    item.DueDate = null;
                    item.Touch();
                    _store.SaveTodos(_todos);
                    RefreshTodoList();
                    ScheduleSync();
                };
                menu.Items.Add(clearDateMi);
            }

            MenuItem pinMi = new MenuItem();
            pinMi.Header = item.Pinned ? "取消置顶" : "置顶";
            pinMi.Click += delegate
            {
                item.Pinned = !item.Pinned;
                item.Touch();
                _store.SaveTodos(_todos);
                RefreshTodoList();
                ScheduleSync();
            };
            menu.Items.Add(pinMi);

            MenuItem editMi = new MenuItem();
            editMi.Header = "编辑";
            editMi.Click += delegate
            {
                _editingTodoId = item.Id;
                RefreshTodoList();
            };
            menu.Items.Add(editMi);

            MenuItem delMi = new MenuItem();
            delMi.Header = "删除";
            delMi.Click += delegate
            {
                item.Deleted = true;
                item.Touch();
                _store.SaveTodos(_todos);
                RefreshTodoList();
                ScheduleSync();
            };
            menu.Items.Add(delMi);

            row.ContextMenu = menu;
            SetGlassChild(row, grid);
            return row;
        }

        private void RefreshInboxList()
        {
            List<InboxEntry> entries = _store.LoadInboxEntries();
            _inboxListPanel.Children.Clear();
            _inboxCountText.Text = string.Format("{0}", entries.Count);
            _inboxEmptyPill.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (InboxEntry entry in entries)
            {
                _inboxListPanel.Children.Add(BuildInboxRow(entry));
            }
        }

        private UIElement BuildInboxRow(InboxEntry entry)
        {
            Border row = CreateLiquidGlassBox(new CornerRadius(10), new Thickness(9, 6, 9, 6), BrushGlassChip, true);
            row.Margin = new Thickness(0, 3, 0, 3);
            row.Cursor = Cursors.Hand;
            row.ToolTip = entry.FullPath;
            if (entry.IsImage)
            {
                bool previewLoaded = false;
                row.ToolTipOpening += delegate
                {
                    if (previewLoaded)
                    {
                        return;
                    }
                    previewLoaded = true;
                    ImageSource preview = DataStore.TryLoadImageThumbnail(entry.FullPath, 260);
                    if (preview == null)
                    {
                        return;
                    }
                    StackPanel tipPanel = new StackPanel();
                    System.Windows.Controls.Image tipImg = new System.Windows.Controls.Image();
                    tipImg.Source = preview;
                    tipImg.MaxWidth = 240;
                    tipImg.MaxHeight = 180;
                    tipImg.Stretch = Stretch.Uniform;
                    RenderOptions.SetBitmapScalingMode(tipImg, BitmapScalingMode.HighQuality);
                    tipPanel.Children.Add(tipImg);

                    TextBlock tipCaption = new TextBlock();
                    tipCaption.Text = string.Format("{0} · {1}", entry.Name, entry.SizeText);
                    tipCaption.FontSize = 11;
                    tipCaption.Foreground = BrushTextSecondary;
                    tipCaption.Margin = new Thickness(0, 4, 0, 0);
                    tipCaption.TextTrimming = TextTrimming.CharacterEllipsis;
                    tipCaption.MaxWidth = 240;
                    tipPanel.Children.Add(tipCaption);
                    row.ToolTip = tipPanel;
                };
            }
            row.MouseEnter += delegate { row.Background = BrushGlassChipHover; };
            row.MouseLeave += delegate { row.Background = BrushGlassChip; };
            row.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    OpenPath(entry.FullPath);
                }
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (entry.IsImage && entry.Thumbnail != null)
            {
                Border thumbWrap = new Border();
                thumbWrap.Width = 26;
                thumbWrap.Height = 26;
                thumbWrap.CornerRadius = new CornerRadius(5);
                thumbWrap.ClipToBounds = true;
                thumbWrap.Margin = new Thickness(0, 0, 8, 0);
                thumbWrap.VerticalAlignment = VerticalAlignment.Center;
                thumbWrap.BorderThickness = new Thickness(0.8);
                thumbWrap.BorderBrush = BrushCardBorder;

                System.Windows.Controls.Image thumbImg = new System.Windows.Controls.Image();
                thumbImg.Source = entry.Thumbnail;
                thumbImg.Stretch = Stretch.UniformToFill;
                RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
                thumbWrap.Child = thumbImg;
                Grid.SetColumn(thumbWrap, 0);
                grid.Children.Add(thumbWrap);
            }
            else
            {
                System.Windows.Controls.Image iconImg = new System.Windows.Controls.Image();
                iconImg.Width = 16;
                iconImg.Height = 16;
                iconImg.Source = entry.Icon;
                iconImg.Margin = new Thickness(0, 0, 7, 0);
                iconImg.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(iconImg, 0);
                grid.Children.Add(iconImg);
            }

            TextBlock nameTxt = new TextBlock();
            nameTxt.Text = entry.Name;
            nameTxt.FontSize = 13;
            nameTxt.FontWeight = FontWeights.Normal;
            nameTxt.Foreground = BrushTextPrimary;
            nameTxt.TextTrimming = TextTrimming.CharacterEllipsis;
            nameTxt.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(nameTxt, 1);
            grid.Children.Add(nameTxt);

            TextBlock sizeTxt = new TextBlock();
            sizeTxt.Text = entry.SizeText;
            sizeTxt.FontSize = 10.5;
            sizeTxt.FontWeight = FontWeights.Normal;
            sizeTxt.Foreground = BrushTextSecondary;
            Border sizePill = CreateMicroPill(new Thickness(6, 1, 6, 1), new Thickness(8, 0, 0, 0));
            sizePill.Child = sizeTxt;
            Grid.SetColumn(sizePill, 2);
            grid.Children.Add(sizePill);

            ContextMenu menu = new ContextMenu();
            MenuItem openMi = new MenuItem();
            openMi.Header = "打开";
            openMi.Click += delegate { OpenPath(entry.FullPath); };
            menu.Items.Add(openMi);

            MenuItem copyFileMi = new MenuItem();
            copyFileMi.Header = "复制文件";
            copyFileMi.Click += delegate
            {
                try
                {
                    StringCollection files = new StringCollection();
                    files.Add(entry.FullPath);
                    Clipboard.SetFileDropList(files);
                    ShowInboxStatus("已复制文件");
                }
                catch (Exception ex)
                {
                    _store.LogError(ex);
                    ShowInboxStatus("复制失败: " + ex.Message);
                }
            };
            menu.Items.Add(copyFileMi);

            if (entry.IsImage)
            {
                MenuItem copyImgMi = new MenuItem();
                copyImgMi.Header = "复制图片内容";
                copyImgMi.Click += delegate
                {
                    try
                    {
                        byte[] imgBytes = File.ReadAllBytes(entry.FullPath);
                        using (MemoryStream ms = new MemoryStream(imgBytes))
                        using (System.Drawing.Image raw = System.Drawing.Image.FromStream(ms))
                        using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(raw))
                        {
                            Forms.Clipboard.SetImage(bmp);
                        }
                        ShowInboxStatus("已复制图片内容");
                    }
                    catch (Exception ex)
                    {
                        _store.LogError(ex);
                        ShowInboxStatus("复制图片失败: " + ex.Message);
                    }
                };
                menu.Items.Add(copyImgMi);
            }

            MenuItem revealMi = new MenuItem();
            revealMi.Header = "在资源管理器中显示";
            revealMi.Click += delegate
            {
                Process.Start("explorer.exe", string.Format("/select,\"{0}\"", entry.FullPath));
            };
            menu.Items.Add(revealMi);

            MenuItem copyPathMi = new MenuItem();
            copyPathMi.Header = "复制路径";
            copyPathMi.Click += delegate { Clipboard.SetText(entry.FullPath); };
            menu.Items.Add(copyPathMi);

            menu.Items.Add(new Separator());

            MenuItem delMi = new MenuItem();
            delMi.Header = "移至回收站";
            delMi.Click += delegate
            {
                try
                {
                    _store.SendToRecycleBin(entry);
                    RefreshInboxList();
                    ShowInboxStatus("已移至回收站");
                }
                catch (Exception ex)
                {
                    _store.LogError(ex);
                    ShowInboxStatus("删除失败: " + ex.Message);
                }
            };
            menu.Items.Add(delMi);

            row.ContextMenu = menu;
            SetGlassChild(row, grid);
            return row;
        }

        private void OnInboxDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            bool invert = (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;
            bool move = (_config.DropMode == "move") != invert;
            e.Effects = move ? DragDropEffects.Move : DragDropEffects.Copy;
            _inboxCard.BorderThickness = new Thickness(1);
            _inboxCard.BorderBrush = BrushDropBorder;
            e.Handled = true;
        }

        private void OnInboxDrop(object sender, DragEventArgs e)
        {
            _inboxCard.BorderThickness = new Thickness(0);
            _inboxCard.BorderBrush = BrushTransparent;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0)
            {
                return;
            }

            bool invert = (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;
            bool move = (_config.DropMode == "move") != invert;

            int okCount = 0;
            int failCount = 0;
            foreach (string p in paths)
            {
                try
                {
                    string movedTo = _store.TransferIntoInbox(p, move);
                    if (movedTo != null)
                    {
                        okCount++;
                    }
                }
                catch (Exception ex)
                {
                    failCount++;
                    _store.LogError(ex);
                }
            }

            RefreshInboxList();
            string verb = move ? "移动" : "复制";
            if (failCount > 0)
            {
                ShowInboxStatus(string.Format("已{0} {1} 项，失败 {2} 项", verb, okCount, failCount));
            }
            else if (okCount > 0)
            {
                ShowInboxStatus(string.Format("已{0} {1} 项到 inbox", verb, okCount));
            }
        }

        private void PasteToInbox(bool allowText)
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    StringCollection files = Clipboard.GetFileDropList();
                    int okCount = 0;
                    int failCount = 0;
                    foreach (string p in files)
                    {
                        try
                        {
                            string copiedTo = _store.TransferIntoInbox(p, false);
                            if (copiedTo != null)
                            {
                                okCount++;
                            }
                        }
                        catch (Exception ex)
                        {
                            failCount++;
                            _store.LogError(ex);
                        }
                    }

                    RefreshInboxList();
                    if (failCount > 0)
                    {
                        ShowInboxStatus(string.Format("已粘贴 {0} 项，失败 {1} 项", okCount, failCount));
                    }
                    else if (okCount > 0)
                    {
                        ShowInboxStatus(string.Format("已粘贴 {0} 项到 inbox", okCount));
                    }
                    return;
                }

                byte[] pngBytes = TryExtractClipboardPngBytes();
                if (pngBytes != null && pngBytes.Length > 8)
                {
                    string savedImg = _store.SavePngBytesToInbox(pngBytes);
                    RefreshInboxList();
                    ShowInboxStatus("已粘贴图片: " + System.IO.Path.GetFileName(savedImg));
                    return;
                }

                if (allowText && Clipboard.ContainsText())
                {
                    string text = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        string savedDoc = _store.SaveClipboardTextToInbox(text);
                        RefreshInboxList();
                        ShowInboxStatus("已粘贴文档: " + System.IO.Path.GetFileName(savedDoc));
                        return;
                    }
                }

                ShowInboxStatus(allowText ? "剪贴板无可粘贴的文件、图片或文本" : "剪贴板无可粘贴的文件或图片");
            }
            catch (Exception ex)
            {
                _store.LogError(ex);
                ShowInboxStatus("读取剪贴板失败，请重试");
            }
        }

        /* 按 PNG 流 -> GDI+ -> WPF 顺序提取图像，避开 .NET 4.8 WPF 剪贴板透明通道变黑问题 */
        private static byte[] TryExtractClipboardPngBytes()
        {
            if (Clipboard.ContainsData("PNG"))
            {
                Stream pngStream = Clipboard.GetData("PNG") as Stream;
                if (pngStream != null)
                {
                    byte[] raw = ReadAllBytes(pngStream);
                    if (raw != null && raw.Length > 8)
                    {
                        return raw;
                    }
                }
            }

            if (Forms.Clipboard.ContainsImage())
            {
                using (System.Drawing.Image img = Forms.Clipboard.GetImage())
                {
                    if (img != null)
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            img.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                            return ms.ToArray();
                        }
                    }
                }
            }

            if (Clipboard.ContainsImage())
            {
                BitmapSource src = Clipboard.GetImage();
                if (src != null)
                {
                    PngBitmapEncoder encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(src));
                    using (MemoryStream ms = new MemoryStream())
                    {
                        encoder.Save(ms);
                        return ms.ToArray();
                    }
                }
            }

            return null;
        }

        private static byte[] ReadAllBytes(Stream stream)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                if (stream.CanSeek)
                {
                    stream.Position = 0;
                }
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private void ShowInboxStatus(string msg)
        {
            _inboxStatusText.Text = msg;
            _statusClearTimer.Stop();
            _statusClearTimer.Start();
        }

        private void UpdateDropModeVisual()
        {
            bool isMove = _config.DropMode == "move";
            _dropModeText.Text = isMove ? "移动" : "复制";
            _inboxEmptyText.Text = isMove
                ? "拖入文件到此，或点「粘贴」/ Ctrl+V\n支持轻量文档、截图与图片（默认移动，按住 Ctrl 复制）"
                : "拖入文件到此，或点「粘贴」/ Ctrl+V\n支持轻量文档、截图与图片（默认复制，按住 Ctrl 移动）";
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.CompositionTarget.BackgroundColor = Colors.Transparent;
                _hwndSource.AddHook(WndProc);
            }

            NativeMethods.ApplyToolWindowStyle(_hwnd);
            ApplyCurrentBackdrop();
            NativeMethods.AttachToDesktop(_hwnd);
            RegisterGlobalHotkey();
        }

        private void RegisterGlobalHotkey()
        {
            if (NativeMethods.RegisterHotKey(_hwnd, HotkeyId, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_Q))
            {
                _activeHotkeyLabel = "Alt+Q";
            }
            else if (NativeMethods.RegisterHotKey(_hwnd, HotkeyId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_Q))
            {
                _activeHotkeyLabel = "Ctrl+Alt+Q";
            }
            else if (NativeMethods.RegisterHotKey(_hwnd, HotkeyId, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_OEM_3))
            {
                _activeHotkeyLabel = "Alt+~";
            }
            else
            {
                _activeHotkeyLabel = "热键占用";
            }

            if (_hotkeyHintText != null)
            {
                _hotkeyHintText.Text = _activeHotkeyLabel;
            }
            if (_pinBtn != null)
            {
                _pinBtn.ToolTip = string.Format("切换置顶呼出 / 贴回壁纸 ({0})", _activeHotkeyLabel);
            }
            if (_trayIcon != null)
            {
                _trayIcon.Text = string.Format("JustFrame-DeskTray - {0} 切换置顶", _activeHotkeyLabel);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                if (!IsVisible)
                {
                    Show();
                    SetTopmostMode(true);
                }
                else
                {
                    ToggleMode();
                }
                handled = true;
                return IntPtr.Zero;
            }

            if (NativeMethods.WakeupMessage != 0 && msg == NativeMethods.WakeupMessage)
            {
                if (!IsVisible) Show();
                SetTopmostMode(true);
                handled = true;
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_NCHITTEST && !_config.IsLocked)
            {
                int lp = lParam.ToInt32();
                int x = (short)(lp & 0xFFFF);
                int y = (short)((lp >> 16) & 0xFFFF);
                NativeMethods.RECT rect;
                if (NativeMethods.GetWindowRect(hwnd, out rect))
                {
                    const int edge = 6;
                    bool onLeft = x >= rect.Left && x < rect.Left + edge;
                    bool onRight = x <= rect.Right && x > rect.Right - edge;
                    bool onTop = y >= rect.Top && y < rect.Top + edge;
                    bool onBottom = y <= rect.Bottom && y > rect.Bottom - edge;

                    int hit = 0;
                    if (onTop && onLeft) hit = NativeMethods.HTTOPLEFT;
                    else if (onTop && onRight) hit = NativeMethods.HTTOPRIGHT;
                    else if (onBottom && onLeft) hit = NativeMethods.HTBOTTOMLEFT;
                    else if (onBottom && onRight) hit = NativeMethods.HTBOTTOMRIGHT;
                    else if (onLeft) hit = NativeMethods.HTLEFT;
                    else if (onRight) hit = NativeMethods.HTRIGHT;
                    else if (onTop) hit = NativeMethods.HTTOP;
                    else if (onBottom) hit = NativeMethods.HTBOTTOM;

                    if (hit != 0)
                    {
                        handled = true;
                        return new IntPtr(hit);
                    }
                }
            }

            if (msg == NativeMethods.WM_EXITSIZEMOVE)
            {
                ScheduleConfigSave();
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_SYSCOMMAND && !_isTopmost)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE)
                {
                    handled = true;
                    return IntPtr.Zero;
                }
            }

            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && !_isTopmost && lParam != IntPtr.Zero)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                pos.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                pos.flags &= ~NativeMethods.SWP_NOZORDER;
                System.Runtime.InteropServices.Marshal.StructureToPtr(pos, lParam, true);
            }

            return IntPtr.Zero;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _isTopmost && _editingTodoId == null)
            {
                SetTopmostMode(false);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (Keyboard.FocusedElement is TextBox)
                {
                    try
                    {
                        bool hasRichItem = Clipboard.ContainsFileDropList()
                            || Clipboard.ContainsData("PNG")
                            || Forms.Clipboard.ContainsImage()
                            || Clipboard.ContainsImage();
                        if (hasRichItem && !Clipboard.ContainsText())
                        {
                            PasteToInbox(false);
                            e.Handled = true;
                        }
                    }
                    catch
                    {
                    }
                    return;
                }

                PasteToInbox(true);
                e.Handled = true;
            }
        }

        private void ToggleMode()
        {
            SetTopmostMode(!_isTopmost);
        }

        private void SetTopmostMode(bool topmost)
        {
            _isTopmost = topmost;
            if (_hwnd != IntPtr.Zero)
            {
                if (topmost)
                {
                    if (!IsVisible) Show();
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Topmost = true;
                    NativeMethods.DetachAndTopmost(_hwnd);
                    Activate();
                    _todoInput.Focus();
                }
                else
                {
                    Topmost = false;
                    NativeMethods.AttachToDesktop(_hwnd);
                }
            }
            UpdateModeVisuals();
        }

        private void UpdateModeVisuals()
        {
            _modeDot.Fill = _isTopmost ? BrushAccent : CreateBrush(215, 132, 88, 52);
            if (_modeRing != null)
            {
                _modeRing.Background = _isTopmost ? CreateBrush(64, 148, 98, 56) : CreateBrush(36, 132, 88, 52);
            }
            _pinBtn.Foreground = _isTopmost ? BrushAccent : BrushTextSecondary;
            _lockBtn.Foreground = _config.IsLocked ? BrushAccent : BrushTextSecondary;
        }

        private void AdjustAlpha(int delta)
        {
            int next = Math.Max(0, Math.Min(216, _config.TintAlpha + delta));
            if (next == _config.TintAlpha)
            {
                return;
            }
            _config.TintAlpha = next;
            ApplyCurrentBackdrop();
            UpdateAlphaVisual();
            ScheduleConfigSave();
        }

        private void UpdateAlphaVisual()
        {
            int pct = (int)Math.Round(_config.TintAlpha / 255.0 * 100.0);
            _alphaLabel.Text = string.Format("{0}%", pct);
        }

        private void ApplyCurrentBackdrop()
        {
            if (_rootBorder != null)
            {
                _rootBorder.Background = CreateOuterGlassBrush(_config.TintAlpha, _config.BaseR, _config.BaseG, _config.BaseB);
            }
            UpdatePopupBackdrop();
        }

        private void UpdateNotesBackdrop()
        {
            if (_notesHost == null || _notesBox == null)
            {
                return;
            }
            bool active = _notesBox.IsKeyboardFocused || !string.IsNullOrEmpty(_notesBox.Text);
            _notesHost.Background = active ? BrushGlassChip : BrushTransparent;
            _notesHost.BorderBrush = active ? BrushGlassRim : BrushTransparent;
            if (_notesHintPill != null)
            {
                _notesHintPill.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void SwitchNoteTab(string tabName, bool animate)
        {
            string next = DataStore.NormalizeNoteTab(tabName);
            if (animate && string.Equals(_config.ActiveNoteTab, next, StringComparison.Ordinal))
            {
                return;
            }

            _notesSaveTimer.Stop();
            FlushNotes();

            _config.ActiveNoteTab = next;
            ScheduleConfigSave();

            _suppressNoteSave = true;
            _notesBox.Text = _store.LoadNotes(_config.ActiveNoteTab);
            _suppressNoteSave = false;
            _notesStatusText.Text = "已保存";
            UpdateNotesBackdrop();

            int idx = Array.IndexOf(DataStore.NoteTabs, _config.ActiveNoteTab);
            UpdateNoteTabVisuals(idx >= 0 ? idx : 0, animate);
            if (_openMdBtn != null)
            {
                _openMdBtn.ToolTip = string.Format("用默认编辑器打开 {0}.md", _config.ActiveNoteTab);
            }

            if (animate && _notesBox != null)
            {
                DoubleAnimation fade = new DoubleAnimation(0.45, 1.0, new Duration(TimeSpan.FromMilliseconds(140)));
                fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _notesBox.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }

        private void UpdateNoteTabVisuals(int index, bool animate)
        {
            double targetX = index * NoteTabSlotWidth;
            if (_noteTabThumbTransform != null)
            {
                if (animate)
                {
                    DoubleAnimation slide = new DoubleAnimation(targetX, new Duration(TimeSpan.FromMilliseconds(200)));
                    slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                    _noteTabThumbTransform.BeginAnimation(TranslateTransform.XProperty, slide);
                }
                else
                {
                    _noteTabThumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
                    _noteTabThumbTransform.X = targetX;
                }
            }

            if (_noteTabLabels != null)
            {
                for (int i = 0; i < _noteTabLabels.Length; i++)
                {
                    bool active = i == index;
                    _noteTabLabels[i].Foreground = active ? BrushTextPrimary : BrushTextSecondary;
                    _noteTabLabels[i].FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                }
            }
        }

        private void FlushNotes()
        {
            try
            {
                _store.SaveNotes(_config.ActiveNoteTab, _notesBox.Text);
                _notesStatusText.Text = "已保存";
                ScheduleSync();
            }
            catch (Exception ex)
            {
                _store.LogError(ex);
                _notesStatusText.Text = "保存失败";
            }
        }

        private void ScheduleSync()
        {
            if (!_config.SyncEnabled || string.IsNullOrEmpty(_config.SyncToken) || _syncDebounceTimer == null)
            {
                return;
            }
            _syncDebounceTimer.Stop();
            _syncDebounceTimer.Start();
        }

        private void TriggerCloudSync()
        {
            if (!_config.SyncEnabled || string.IsNullOrEmpty(_config.SyncToken) || _syncClient == null)
            {
                return;
            }
            if (_syncStatusBtn != null)
            {
                _syncStatusBtn.Visibility = Visibility.Visible;
                _syncStatusBtn.Content = "同步中";
                _syncStatusBtn.Foreground = BrushTextSecondary;
            }

            _suppressInboxSync = true;
            _syncClient.RunAsync(_config.SyncUrl, _config.SyncToken, _todos, delegate (SyncResult result)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _suppressInboxSync = false;
                    if (result.Ok)
                    {
                        _lastSyncTime = DateTime.Now;
                        if (_syncStatusBtn != null)
                        {
                            _syncStatusBtn.Content = "已同步";
                            _syncStatusBtn.Foreground = BrushAccent;
                            _syncStatusBtn.ToolTip = string.Format("上次同步: {0:HH:mm:ss}（{1}）", _lastSyncTime, _config.SyncUrl);
                        }
                        if (result.TodosChanged && result.MergedTodos != null && _editingTodoId == null)
                        {
                            _todos = result.MergedTodos;
                            RefreshTodoList();
                        }
                        if (result.NotesChanged && !(_notesBox.IsKeyboardFocused && _notesSaveTimer.IsEnabled))
                        {
                            _suppressNoteSave = true;
                            _notesBox.Text = _store.LoadNotes(_config.ActiveNoteTab);
                            _suppressNoteSave = false;
                            UpdateNotesBackdrop();
                        }
                        if (result.InboxChanged)
                        {
                            RefreshInboxList();
                        }
                    }
                    else
                    {
                        if (_syncStatusBtn != null)
                        {
                            _syncStatusBtn.Content = "离线";
                            _syncStatusBtn.Foreground = BrushDueOverdue;
                            _syncStatusBtn.ToolTip = string.Format("同步失败: {0}", result.Message);
                        }
                    }
                }));
            });
        }

        private void OnWindowGeometryChanged(object sender, EventArgs e)
        {
            ScheduleConfigSave();
        }

        private void ScheduleConfigSave()
        {
            _configSaveTimer.Stop();
            _configSaveTimer.Start();
        }

        private void SaveCurrentConfig()
        {
            if (WindowState == WindowState.Normal)
            {
                _config.Left = Left;
                _config.Top = Top;
                _config.Width = ActualWidth > 0 ? ActualWidth : Width;
                _config.Height = ActualHeight > 0 ? ActualHeight : Height;
            }

            if (_leftCol != null && _rightCol != null && _leftCol.ActualWidth > 0 && _rightCol.ActualWidth > 0)
            {
                _config.LeftColRatio = _leftCol.ActualWidth;
                _config.RightColRatio = _rightCol.ActualWidth;
            }
            if (_todoDdlRow != null && _todoAnytimeRow != null && _todoDdlRow.ActualHeight > 0 && _todoAnytimeRow.ActualHeight > 0)
            {
                _config.TodoDdlRowRatio = _todoDdlRow.ActualHeight;
                _config.TodoAnytimeRowRatio = _todoAnytimeRow.ActualHeight;
            }
            if (_notesRow != null && _inboxRow != null && _notesRow.ActualHeight > 0 && _inboxRow.ActualHeight > 0)
            {
                _config.NotesRowRatio = _notesRow.ActualHeight;
                _config.InboxRowRatio = _inboxRow.ActualHeight;
            }

            _store.SaveConfig(_config);
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isExiting)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _clockTimer.Stop();
            if (_syncTimer != null) _syncTimer.Stop();
            if (_syncDebounceTimer != null) _syncDebounceTimer.Stop();
            FlushNotes();
            SaveCurrentConfig();

            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            }
            if (_inboxWatcher != null)
            {
                _inboxWatcher.EnableRaisingEvents = false;
                _inboxWatcher.Dispose();
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
        }

        private void ExitApplication()
        {
            _isExiting = true;
            Close();
            Application.Current.Shutdown();
        }

        private static void OpenPath(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private static Border CreateLiquidGlassBox(CornerRadius radius, Thickness padding, System.Windows.Media.Brush bg, bool withSheen)
        {
            Border box = new Border();
            box.Background = bg;
            box.BorderBrush = BrushGlassRim;
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = radius;
            box.Padding = padding;
            box.Tag = withSheen;
            return box;
        }

        private static void SetGlassChild(Border box, UIElement content)
        {
            bool withSheen = (box.Tag is bool) && (bool)box.Tag;
            if (!withSheen)
            {
                box.Child = content;
                return;
            }

            Grid host = new Grid();
            Border sheen = new Border();
            sheen.Height = 1;
            sheen.Background = BrushTopSheen;
            sheen.VerticalAlignment = VerticalAlignment.Top;
            sheen.Margin = new Thickness(-Math.Max(0, box.Padding.Left - 8), -Math.Max(0, box.Padding.Top - 1), -Math.Max(0, box.Padding.Right - 8), 0);
            sheen.IsHitTestVisible = false;
            host.Children.Add(sheen);
            host.Children.Add(content);
            box.Child = host;
        }

        private static Border CreateMicroPill(Thickness padding, Thickness margin)
        {
            Border pill = new Border();
            pill.Background = BrushMicroPillBg;
            pill.CornerRadius = new CornerRadius(7);
            pill.Padding = padding;
            pill.Margin = margin;
            pill.VerticalAlignment = VerticalAlignment.Center;
            return pill;
        }

        private void InstallSlimScrollBarStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
                "<Setter Property='Width' Value='5'/>" +
                "<Setter Property='MinWidth' Value='5'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Margin' Value='3,2,0,2'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='ScrollBar'>" +
                "<Grid Background='Transparent'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='true'>" +
                "<Track.Thumb>" +
                "<Thumb>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='Thumb'>" +
                "<Border x:Name='tb' Background='#55785A40' CornerRadius='2.5'/>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='tb' Property='Background' Value='#95785A40'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            Style sbStyle = System.Windows.Markup.XamlReader.Parse(xaml) as Style;
            if (sbStyle != null)
            {
                Resources.Add(typeof(ScrollBar), sbStyle);
            }
        }

        /* 注入全局应用程序级资源，使独立 PopupRoot 下的右键菜单与提示框同步为暖米色液态玻璃 */
        private void InstallLiquidGlassOverlayStyles()
        {
            const string xaml =
                "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<LinearGradientBrush x:Key='JfGlassMenuBg' StartPoint='0,0' EndPoint='0.15,1'>" +
                "<GradientStop Color='#F4FFFDF7' Offset='0.0'/>" +
                "<GradientStop Color='#EAF8EFE0' Offset='0.45'/>" +
                "<GradientStop Color='#F0EDE0CA' Offset='1.0'/>" +
                "</LinearGradientBrush>" +
                "<LinearGradientBrush x:Key='JfGlassMenuRim' StartPoint='0,0' EndPoint='1,1'>" +
                "<GradientStop Color='#EBFFFFFF' Offset='0.0'/>" +
                "<GradientStop Color='#75FFFFFF' Offset='0.48'/>" +
                "<GradientStop Color='#7A765C44' Offset='1.0'/>" +
                "</LinearGradientBrush>" +
                "<Style TargetType='ContextMenu'>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='BorderThickness' Value='0'/>" +
                "<Setter Property='HasDropShadow' Value='False'/>" +
                "<Setter Property='SnapsToDevicePixels' Value='True'/>" +
                "<Setter Property='UseLayoutRounding' Value='True'/>" +
                "<Setter Property='TextOptions.TextFormattingMode' Value='Ideal'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='ContextMenu'>" +
                "<Border CornerRadius='11' Padding='4' BorderThickness='1' " +
                "Background='{StaticResource JfGlassMenuBg}' BorderBrush='{StaticResource JfGlassMenuRim}'>" +
                "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                "</Border>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>" +
                "<Style TargetType='MenuItem'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='Foreground' Value='#FF2D221A'/>" +
                "<Setter Property='FontFamily' Value='Microsoft YaHei UI'/>" +
                "<Setter Property='FontSize' Value='12.5'/>" +
                "<Setter Property='Cursor' Value='Hand'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='MenuItem'>" +
                "<Border x:Name='bg' CornerRadius='7' Background='Transparent' Padding='11,5.5,14,5.5' Margin='0,1,0,1'>" +
                "<ContentPresenter ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsHighlighted' Value='True'>" +
                "<Setter TargetName='bg' Property='Background' Value='#2B946238'/>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'>" +
                "<Setter Property='Foreground' Value='#907E6856'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>" +
                "<Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='Margin' Value='8,3,8,3'/>" +
                "<Setter Property='Height' Value='1'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='Separator'>" +
                "<Border Height='1' Background='#367C6046'/>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>" +
                "<Style TargetType='ToolTip'>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='BorderThickness' Value='0'/>" +
                "<Setter Property='HasDropShadow' Value='False'/>" +
                "<Setter Property='Foreground' Value='#FF2D221A'/>" +
                "<Setter Property='FontFamily' Value='Microsoft YaHei UI'/>" +
                "<Setter Property='FontSize' Value='11.5'/>" +
                "<Setter Property='SnapsToDevicePixels' Value='True'/>" +
                "<Setter Property='UseLayoutRounding' Value='True'/>" +
                "<Setter Property='TextOptions.TextFormattingMode' Value='Ideal'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='ToolTip'>" +
                "<Border CornerRadius='9' Padding='8,5,8,5' BorderThickness='1' " +
                "Background='{StaticResource JfGlassMenuBg}' BorderBrush='{StaticResource JfGlassMenuRim}'>" +
                "<ContentPresenter/>" +
                "</Border>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>" +
                "</ResourceDictionary>";

            ResourceDictionary dict = System.Windows.Markup.XamlReader.Parse(xaml) as ResourceDictionary;
            if (dict != null && Application.Current != null)
            {
                Application.Current.Resources.MergedDictionaries.Add(dict);
            }
        }

        private static System.Windows.Media.LinearGradientBrush CreateLiquidGlassBrush(byte topA, byte midA, byte botA)
        {
            System.Windows.Media.LinearGradientBrush brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(0.15, 1);
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(topA, 255, 252, 245), 0.0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(midA, 249, 242, 229), 0.42));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(botA, 240, 230, 213), 1.0));
            brush.Freeze();
            return brush;
        }

        private static System.Windows.Media.LinearGradientBrush CreateGlassRimBrush(byte whiteA, byte midWhiteA, byte mossA)
        {
            System.Windows.Media.LinearGradientBrush brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(1, 1);
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(whiteA, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(midWhiteA, 255, 255, 255), 0.48));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(mossA, 118, 92, 68), 1.0));
            brush.Freeze();
            return brush;
        }

        private static System.Windows.Media.LinearGradientBrush CreateTopSheenBrush()
        {
            System.Windows.Media.LinearGradientBrush brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(1, 0);
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(185, 255, 255, 255), 0.5));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0));
            brush.Freeze();
            return brush;
        }

        private static System.Windows.Media.LinearGradientBrush CreateDividerBrush()
        {
            System.Windows.Media.LinearGradientBrush brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(1, 0);
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(118, 255, 255, 255), 0.25));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(85, 124, 96, 70), 0.5));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(118, 255, 255, 255), 0.75));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0));
            brush.Freeze();
            return brush;
        }

        private static System.Windows.Media.LinearGradientBrush CreateVerticalDividerBrush()
        {
            System.Windows.Media.LinearGradientBrush brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(0, 1);
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(118, 255, 255, 255), 0.25));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(85, 124, 96, 70), 0.5));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(118, 255, 255, 255), 0.75));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0));
            brush.Freeze();
            return brush;
        }

        private static System.Windows.Media.Brush CreateOuterGlassBrush(int alpha, int r, int g, int b)
        {
            if (alpha <= 0)
            {
                return BrushTransparent;
            }
            byte topA = (byte)Math.Min(230, alpha + 18);
            byte midA = (byte)Math.Min(230, alpha);
            byte botA = (byte)Math.Min(230, alpha + 10);
            System.Windows.Media.LinearGradientBrush brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(0.25, 1);
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(topA, 255, 252, 245), 0.0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(midA, (byte)r, (byte)g, (byte)b), 0.45));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(botA, (byte)Math.Max(0, r - 6), (byte)Math.Max(0, g - 6), (byte)Math.Max(0, b - 8)), 1.0));
            brush.Freeze();
            return brush;
        }

        private static Border CreateSectionCard()
        {
            Border card = new Border();
            card.Background = BrushCardBg;
            card.BorderBrush = BrushTransparent;
            card.BorderThickness = new Thickness(0);
            card.CornerRadius = new CornerRadius(6);
            card.Padding = new Thickness(2, 6, 2, 6);
            return card;
        }

        private static TextBlock CreateSectionTitle(string text)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 14;
            tb.FontWeight = FontWeights.Bold;
            tb.Foreground = BrushTextPrimary;
            return tb;
        }

        private static Button CreateIconButton(string glyph, string tooltip)
        {
            Button btn = new Button();
            btn.Content = glyph;
            btn.Width = 24;
            btn.Height = 24;
            btn.FontSize = 12;
            btn.FontWeight = FontWeights.Bold;
            btn.Foreground = BrushTextSecondary;
            btn.Background = BrushTransparent;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.Template = CreateFlatButtonTemplate(new CornerRadius(8));
            return btn;
        }

        private static Button CreateTextLinkButton(string text, string tooltip)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontSize = 11.5;
            btn.FontWeight = FontWeights.Normal;
            btn.Foreground = BrushTextSecondary;
            btn.Background = BrushTransparent;
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(5, 1, 5, 1);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.Template = CreateFlatButtonTemplate(new CornerRadius(8));
            return btn;
        }

        private static ControlTemplate CreateFlatButtonTemplate(CornerRadius radius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, radius);

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
            border.AppendChild(content);

            tpl.VisualTree = border;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            hover.Setters.Add(new Setter(Border.BackgroundProperty, BrushHoverBg, "bd"));
            tpl.Triggers.Add(hover);

            return tpl;
        }

        private static System.Drawing.Icon CreateTrayIconBitmap()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                using (System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    int r = 7;
                    path.AddArc(2, 2, r * 2, r * 2, 180, 90);
                    path.AddArc(30 - r * 2, 2, r * 2, r * 2, 270, 90);
                    path.AddArc(30 - r * 2, 30 - r * 2, r * 2, r * 2, 0, 90);
                    path.AddArc(2, 30 - r * 2, r * 2, r * 2, 90, 90);
                    path.CloseFigure();

                    using (SolidBrush bg = new SolidBrush(System.Drawing.Color.FromArgb(225, 28, 32, 38)))
                    {
                        g.FillPath(bg, path);
                    }
                    using (System.Drawing.Pen border = new System.Drawing.Pen(System.Drawing.Color.FromArgb(220, 90, 200, 250), 2f))
                    {
                        g.DrawPath(border, path);
                    }
                }

                using (SolidBrush line = new SolidBrush(System.Drawing.Color.FromArgb(235, 240, 240, 240)))
                {
                    g.FillRectangle(line, 9, 10, 14, 2);
                    g.FillRectangle(line, 9, 15, 11, 2);
                }
                using (SolidBrush accent = new SolidBrush(System.Drawing.Color.FromArgb(255, 90, 200, 250)))
                {
                    g.FillRectangle(accent, 9, 20, 8, 2);
                }

                IntPtr hIcon = bmp.GetHicon();
                return System.Drawing.Icon.FromHandle(hIcon);
            }
        }

        private static System.Windows.Media.SolidColorBrush CreateBrush(byte a, byte r, byte g, byte b)
        {
            System.Windows.Media.SolidColorBrush brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
