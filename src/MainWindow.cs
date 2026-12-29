using System;
using System.Collections.Generic;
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
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DeskTray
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
        private bool _isResizingOrMoving;
        private bool _suppressNoteSave;

        private Forms.NotifyIcon _trayIcon;
        private FileSystemWatcher _inboxWatcher;
        private DispatcherTimer _inboxRefreshTimer;
        private DispatcherTimer _notesSaveTimer;
        private DispatcherTimer _statusClearTimer;
        private DispatcherTimer _configSaveTimer;

        private Border _rootBorder;
        private Grid _contentGrid;
        private RowDefinition _todoRow;
        private RowDefinition _notesRow;
        private RowDefinition _inboxRow;

        private Ellipse _modeDot;
        private TextBlock _alphaLabel;
        private Button _blurBtn;
        private Button _pinBtn;
        private Button _lockBtn;

        private TextBlock _todoCountText;
        private TextBox _todoInput;
        private StackPanel _todoListPanel;
        private string _editingTodoId;

        private TextBlock _notesStatusText;
        private TextBox _notesBox;

        private Border _inboxCard;
        private TextBlock _inboxCountText;
        private TextBlock _dropModeText;
        private Border _dropModeBadge;
        private TextBlock _inboxStatusText;
        private TextBlock _inboxEmptyText;
        private StackPanel _inboxListPanel;

        private static readonly System.Windows.Media.Brush BrushTextPrimary = CreateBrush(248, 255, 255, 255);
        private static readonly System.Windows.Media.Brush BrushTextSecondary = CreateBrush(215, 240, 240, 240);
        private static readonly System.Windows.Media.Brush BrushTextMuted = CreateBrush(165, 225, 225, 225);
        private static readonly System.Windows.Media.Brush BrushAccent = CreateBrush(255, 90, 200, 250);
        private static readonly System.Windows.Media.Brush BrushCardBg = CreateBrush(26, 0, 0, 0);
        private static readonly System.Windows.Media.Brush BrushCardBorder = CreateBrush(32, 255, 255, 255);
        private static readonly System.Windows.Media.Brush BrushDropBorder = CreateBrush(180, 90, 200, 250);
        private static readonly System.Windows.Media.Brush BrushInputBg = CreateBrush(38, 0, 0, 0);
        private static readonly System.Windows.Media.Brush BrushHoverBg = CreateBrush(36, 255, 255, 255);
        private static readonly System.Windows.Media.Brush BrushOuterBorder = CreateBrush(44, 255, 255, 255);
        private static readonly System.Windows.Media.Brush BrushTransparent = System.Windows.Media.Brushes.Transparent;

        public MainWindow(DataStore store)
        {
            _store = store;
            _config = _store.LoadConfig();
            _todos = _store.LoadTodos();

            InitWindowProperties();
            InitTimers();
            BuildUi();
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
            Title = "DeskTray";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            Background = BrushTransparent;
            ShowInTaskbar = false;
            FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
            MinWidth = 280;
            MinHeight = 380;
            Width = _config.Width;
            Height = _config.Height;

            Rect work = SystemParameters.WorkArea;
            if (_config.Left < 0 || _config.Top < 0 || _config.Left > work.Right - 60 || _config.Top > work.Bottom - 60)
            {
                Left = Math.Max(work.Left + 16, work.Right - Width - 24);
                Top = work.Top + 48;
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
        }

        private void BuildUi()
        {
            _rootBorder = new Border();
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.BorderBrush = BrushOuterBorder;
            _rootBorder.CornerRadius = new CornerRadius(8);
            _rootBorder.Margin = new Thickness(0);
            _rootBorder.Background = CreateBrush((byte)_config.TintAlpha, (byte)_config.BaseR, (byte)_config.BaseG, (byte)_config.BaseB);
            _rootBorder.Padding = new Thickness(12, 8, 12, 12);

            Grid outerGrid = new Grid();
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            UIElement topBar = BuildTopBar();
            Grid.SetRow(topBar, 0);
            outerGrid.Children.Add(topBar);

            _contentGrid = new Grid();
            _todoRow = new RowDefinition { Height = new GridLength(_config.TodoRowRatio, GridUnitType.Star), MinHeight = 96 };
            _notesRow = new RowDefinition { Height = new GridLength(_config.NotesRowRatio, GridUnitType.Star), MinHeight = 84 };
            _inboxRow = new RowDefinition { Height = new GridLength(_config.InboxRowRatio, GridUnitType.Star), MinHeight = 104 };

            _contentGrid.RowDefinitions.Add(_todoRow);
            _contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            _contentGrid.RowDefinitions.Add(_notesRow);
            _contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            _contentGrid.RowDefinitions.Add(_inboxRow);

            UIElement todoCard = BuildTodoCard();
            Grid.SetRow(todoCard, 0);
            _contentGrid.Children.Add(todoCard);

            GridSplitter sp1 = BuildSplitter();
            Grid.SetRow(sp1, 1);
            _contentGrid.Children.Add(sp1);

            UIElement notesCard = BuildNotesCard();
            Grid.SetRow(notesCard, 2);
            _contentGrid.Children.Add(notesCard);

            GridSplitter sp2 = BuildSplitter();
            Grid.SetRow(sp2, 3);
            _contentGrid.Children.Add(sp2);

            UIElement inboxCard = BuildInboxCard();
            Grid.SetRow(inboxCard, 4);
            _contentGrid.Children.Add(inboxCard);

            Grid.SetRow(_contentGrid, 1);
            outerGrid.Children.Add(_contentGrid);

            _rootBorder.Child = outerGrid;
            Content = _rootBorder;
        }

        private UIElement BuildTopBar()
        {
            Grid bar = new Grid();
            bar.Background = BrushTransparent;
            bar.Margin = new Thickness(0, 0, 0, 4);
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

            _modeDot = new Ellipse();
            _modeDot.Width = 7;
            _modeDot.Height = 7;
            _modeDot.Margin = new Thickness(2, 0, 7, 0);
            left.Children.Add(_modeDot);

            TextBlock title = new TextBlock();
            title.Text = "DeskTray";
            title.FontSize = 13;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = BrushTextPrimary;
            left.Children.Add(title);

            TextBlock hint = new TextBlock();
            hint.Text = "Alt+Q";
            hint.FontSize = 10;
            hint.Foreground = BrushTextMuted;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Margin = new Thickness(8, 1, 0, 0);
            left.Children.Add(hint);

            Grid.SetColumn(left, 0);
            bar.Children.Add(left);

            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;

            Button minusBtn = CreateIconButton("−", "降低不透明度");
            minusBtn.Click += delegate { AdjustAlpha(-12); };
            right.Children.Add(minusBtn);

            _alphaLabel = new TextBlock();
            _alphaLabel.FontSize = 10;
            _alphaLabel.Foreground = BrushTextMuted;
            _alphaLabel.VerticalAlignment = VerticalAlignment.Center;
            _alphaLabel.Width = 28;
            _alphaLabel.TextAlignment = TextAlignment.Center;
            right.Children.Add(_alphaLabel);

            Button plusBtn = CreateIconButton("+", "提高不透明度");
            plusBtn.Click += delegate { AdjustAlpha(12); };
            right.Children.Add(plusBtn);

            _blurBtn = CreateIconButton("轻", "切换轻模糊(任务栏风) / 亚克力磨砂");
            _blurBtn.Margin = new Thickness(4, 0, 0, 0);
            _blurBtn.Click += delegate
            {
                _config.BlurMode = _config.BlurMode == "blur" ? "acrylic" : "blur";
                ApplyCurrentBackdrop(_isResizingOrMoving);
                UpdateModeVisuals();
                SaveCurrentConfig();
            };
            right.Children.Add(_blurBtn);

            _pinBtn = CreateIconButton("置", "切换置顶呼出 / 贴回壁纸 (Alt+Q)");
            _pinBtn.Margin = new Thickness(4, 0, 0, 0);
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

            Grid.SetColumn(right, 1);
            bar.Children.Add(right);

            return bar;
        }

        private GridSplitter BuildSplitter()
        {
            GridSplitter splitter = new GridSplitter();
            splitter.Height = 7;
            splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            splitter.VerticalAlignment = VerticalAlignment.Center;
            splitter.Background = BrushTransparent;
            splitter.ResizeDirection = GridResizeDirection.Rows;
            splitter.ShowsPreview = false;
            splitter.DragCompleted += delegate { ScheduleConfigSave(); };
            return splitter;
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
            _todoCountText.Foreground = BrushTextMuted;
            _todoCountText.VerticalAlignment = VerticalAlignment.Center;
            _todoCountText.Margin = new Thickness(6, 0, 0, 0);
            titleRow.Children.Add(_todoCountText);

            Grid.SetColumn(titleRow, 0);
            header.Children.Add(titleRow);

            Button clearBtn = CreateTextLinkButton("清已完成", "删除所有已勾选的待办");
            clearBtn.Click += delegate
            {
                _todos.RemoveAll(delegate (TodoItem t) { return t.Done; });
                _store.SaveTodos(_todos);
                RefreshTodoList();
            };
            Grid.SetColumn(clearBtn, 1);
            header.Children.Add(clearBtn);

            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            Border inputWrap = new Border();
            inputWrap.Background = BrushInputBg;
            inputWrap.BorderBrush = BrushCardBorder;
            inputWrap.BorderThickness = new Thickness(1);
            inputWrap.CornerRadius = new CornerRadius(6);
            inputWrap.Padding = new Thickness(8, 4, 8, 4);
            inputWrap.Margin = new Thickness(0, 0, 0, 6);

            Grid inputGrid = new Grid();
            TextBlock placeholder = new TextBlock();
            placeholder.Text = "回车添加待办...";
            placeholder.FontSize = 12;
            placeholder.Foreground = BrushTextMuted;
            placeholder.IsHitTestVisible = false;
            placeholder.VerticalAlignment = VerticalAlignment.Center;

            _todoInput = new TextBox();
            _todoInput.Background = BrushTransparent;
            _todoInput.BorderThickness = new Thickness(0);
            _todoInput.Foreground = BrushTextPrimary;
            _todoInput.CaretBrush = BrushTextPrimary;
            _todoInput.FontSize = 12;
            _todoInput.VerticalContentAlignment = VerticalAlignment.Center;
            _todoInput.TextChanged += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(_todoInput.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _todoInput.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    string text = _todoInput.Text.Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        TodoItem item = new TodoItem();
                        item.Text = text;
                        _todos.Add(item);
                        _store.SaveTodos(_todos);
                        _todoInput.Text = string.Empty;
                        RefreshTodoList();
                    }
                    e.Handled = true;
                }
            };

            inputGrid.Children.Add(placeholder);
            inputGrid.Children.Add(_todoInput);
            inputWrap.Child = inputGrid;
            Grid.SetRow(inputWrap, 1);
            grid.Children.Add(inputWrap);

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _todoListPanel = new StackPanel();
            scroller.Content = _todoListPanel;
            Grid.SetRow(scroller, 2);
            grid.Children.Add(scroller);

            card.Child = grid;
            return card;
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
            _notesStatusText.FontSize = 10;
            _notesStatusText.Foreground = BrushTextMuted;
            _notesStatusText.VerticalAlignment = VerticalAlignment.Center;
            _notesStatusText.Margin = new Thickness(8, 1, 0, 0);
            titleRow.Children.Add(_notesStatusText);

            Grid.SetColumn(titleRow, 0);
            header.Children.Add(titleRow);

            Button openMdBtn = CreateTextLinkButton("打开 .md", "用默认编辑器打开 notes.md");
            openMdBtn.Click += delegate
            {
                FlushNotes();
                OpenPath(_store.NotesPath);
            };
            Grid.SetColumn(openMdBtn, 1);
            header.Children.Add(openMdBtn);

            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            _notesBox = new TextBox();
            _notesBox.AcceptsReturn = true;
            _notesBox.TextWrapping = TextWrapping.Wrap;
            _notesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _notesBox.Background = BrushTransparent;
            _notesBox.BorderThickness = new Thickness(0);
            _notesBox.Foreground = BrushTextPrimary;
            _notesBox.CaretBrush = BrushTextPrimary;
            _notesBox.FontSize = 12;
            _notesBox.Padding = new Thickness(2);
            _notesBox.TextChanged += delegate
            {
                if (_suppressNoteSave)
                {
                    return;
                }
                _notesStatusText.Text = "保存中...";
                _notesSaveTimer.Stop();
                _notesSaveTimer.Start();
            };

            Grid.SetRow(_notesBox, 1);
            grid.Children.Add(_notesBox);

            card.Child = grid;
            return card;
        }

        private UIElement BuildInboxCard()
        {
            _inboxCard = CreateSectionCard();
            _inboxCard.AllowDrop = true;
            _inboxCard.DragEnter += OnInboxDragOver;
            _inboxCard.DragOver += OnInboxDragOver;
            _inboxCard.DragLeave += delegate { _inboxCard.BorderBrush = BrushCardBorder; };
            _inboxCard.Drop += OnInboxDrop;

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
            _inboxCountText.Foreground = BrushTextMuted;
            _inboxCountText.VerticalAlignment = VerticalAlignment.Center;
            _inboxCountText.Margin = new Thickness(6, 0, 0, 0);
            titleRow.Children.Add(_inboxCountText);

            Grid.SetColumn(titleRow, 0);
            header.Children.Add(titleRow);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.VerticalAlignment = VerticalAlignment.Center;

            _dropModeBadge = new Border();
            _dropModeBadge.CornerRadius = new CornerRadius(4);
            _dropModeBadge.BorderThickness = new Thickness(1);
            _dropModeBadge.BorderBrush = BrushCardBorder;
            _dropModeBadge.Background = BrushInputBg;
            _dropModeBadge.Padding = new Thickness(6, 1, 6, 1);
            _dropModeBadge.Margin = new Thickness(0, 0, 6, 0);
            _dropModeBadge.Cursor = Cursors.Hand;
            _dropModeBadge.ToolTip = "点击切换拖入默认方式（按住 Ctrl 可临时反转）";

            _dropModeText = new TextBlock();
            _dropModeText.FontSize = 10;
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

            Grid.SetColumn(actions, 1);
            header.Children.Add(actions);

            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            Grid body = new Grid();
            _inboxEmptyText = new TextBlock();
            _inboxEmptyText.FontSize = 11.5;
            _inboxEmptyText.Foreground = BrushTextMuted;
            _inboxEmptyText.TextWrapping = TextWrapping.Wrap;
            _inboxEmptyText.TextAlignment = TextAlignment.Center;
            _inboxEmptyText.HorizontalAlignment = HorizontalAlignment.Center;
            _inboxEmptyText.VerticalAlignment = VerticalAlignment.Center;
            _inboxEmptyText.Margin = new Thickness(10);
            body.Children.Add(_inboxEmptyText);

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _inboxListPanel = new StackPanel();
            scroller.Content = _inboxListPanel;
            body.Children.Add(scroller);

            Grid.SetRow(body, 1);
            grid.Children.Add(body);

            _inboxStatusText = new TextBlock();
            _inboxStatusText.FontSize = 10.5;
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
            _trayIcon.Text = "DeskTray - Alt+Q 切换置顶";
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
            _notesBox.Text = _store.LoadNotes();
            _suppressNoteSave = false;

            RefreshTodoList();
            RefreshInboxList();
            UpdateDropModeVisual();
        }

        private void RefreshTodoList()
        {
            _todoListPanel.Children.Clear();

            List<TodoItem> sorted = new List<TodoItem>(_todos);
            sorted.Sort(delegate (TodoItem a, TodoItem b)
            {
                int doneCmp = a.Done.CompareTo(b.Done);
                if (doneCmp != 0) return doneCmp;
                int pinCmp = b.Pinned.CompareTo(a.Pinned);
                if (pinCmp != 0) return pinCmp;
                return string.Compare(b.CreatedAt, a.CreatedAt, StringComparison.Ordinal);
            });

            int openCount = 0;
            foreach (TodoItem t in sorted)
            {
                if (!t.Done) openCount++;
                _todoListPanel.Children.Add(BuildTodoRow(t));
            }
            _todoCountText.Text = string.Format("{0}", openCount);
        }

        private UIElement BuildTodoRow(TodoItem item)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(5);
            row.Padding = new Thickness(4, 3, 4, 3);
            row.Margin = new Thickness(0, 1, 0, 1);
            row.Background = BrushTransparent;
            row.MouseEnter += delegate { row.Background = BrushHoverBg; };
            row.MouseLeave += delegate { row.Background = BrushTransparent; };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border checkBox = new Border();
            checkBox.Width = 14;
            checkBox.Height = 14;
            checkBox.CornerRadius = new CornerRadius(3);
            checkBox.BorderThickness = new Thickness(1);
            checkBox.BorderBrush = item.Done ? BrushAccent : CreateBrush(130, 230, 230, 230);
            checkBox.Background = item.Done ? CreateBrush(160, 90, 200, 250) : BrushTransparent;
            checkBox.Margin = new Thickness(0, 1, 8, 0);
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
                _store.SaveTodos(_todos);
                RefreshTodoList();
            };
            Grid.SetColumn(checkBox, 0);
            grid.Children.Add(checkBox);

            if (_editingTodoId == item.Id)
            {
                TextBox editBox = new TextBox();
                editBox.Text = item.Text;
                editBox.FontSize = 12;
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
                        _store.SaveTodos(_todos);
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
                txt.FontSize = 12;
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

            if (item.Pinned)
            {
                TextBlock pinTag = new TextBlock();
                pinTag.Text = "顶";
                pinTag.FontSize = 9.5;
                pinTag.Foreground = BrushAccent;
                pinTag.Margin = new Thickness(6, 0, 2, 0);
                pinTag.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(pinTag, 2);
                grid.Children.Add(pinTag);
            }

            ContextMenu menu = new ContextMenu();
            MenuItem pinMi = new MenuItem();
            pinMi.Header = item.Pinned ? "取消置顶" : "置顶";
            pinMi.Click += delegate
            {
                item.Pinned = !item.Pinned;
                _store.SaveTodos(_todos);
                RefreshTodoList();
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
                _todos.Remove(item);
                _store.SaveTodos(_todos);
                RefreshTodoList();
            };
            menu.Items.Add(delMi);

            row.ContextMenu = menu;
            row.Child = grid;
            return row;
        }

        private void RefreshInboxList()
        {
            List<InboxEntry> entries = _store.LoadInboxEntries();
            _inboxListPanel.Children.Clear();
            _inboxCountText.Text = string.Format("{0}", entries.Count);
            _inboxEmptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (InboxEntry entry in entries)
            {
                _inboxListPanel.Children.Add(BuildInboxRow(entry));
            }
        }

        private UIElement BuildInboxRow(InboxEntry entry)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(5);
            row.Padding = new Thickness(4, 3, 6, 3);
            row.Margin = new Thickness(0, 1, 0, 1);
            row.Background = BrushTransparent;
            row.Cursor = Cursors.Hand;
            row.ToolTip = entry.FullPath;
            row.MouseEnter += delegate { row.Background = BrushHoverBg; };
            row.MouseLeave += delegate { row.Background = BrushTransparent; };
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

            System.Windows.Controls.Image iconImg = new System.Windows.Controls.Image();
            iconImg.Width = 16;
            iconImg.Height = 16;
            iconImg.Source = entry.Icon;
            iconImg.Margin = new Thickness(0, 0, 7, 0);
            iconImg.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(iconImg, 0);
            grid.Children.Add(iconImg);

            TextBlock nameTxt = new TextBlock();
            nameTxt.Text = entry.Name;
            nameTxt.FontSize = 12;
            nameTxt.Foreground = BrushTextPrimary;
            nameTxt.TextTrimming = TextTrimming.CharacterEllipsis;
            nameTxt.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(nameTxt, 1);
            grid.Children.Add(nameTxt);

            TextBlock sizeTxt = new TextBlock();
            sizeTxt.Text = entry.SizeText;
            sizeTxt.FontSize = 10;
            sizeTxt.Foreground = BrushTextMuted;
            sizeTxt.Margin = new Thickness(8, 0, 0, 0);
            sizeTxt.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(sizeTxt, 2);
            grid.Children.Add(sizeTxt);

            ContextMenu menu = new ContextMenu();
            MenuItem openMi = new MenuItem();
            openMi.Header = "打开";
            openMi.Click += delegate { OpenPath(entry.FullPath); };
            menu.Items.Add(openMi);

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
            row.Child = grid;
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
            _inboxCard.BorderBrush = BrushDropBorder;
            e.Handled = true;
        }

        private void OnInboxDrop(object sender, DragEventArgs e)
        {
            _inboxCard.BorderBrush = BrushCardBorder;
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
                ? "拖入文件或文件夹到此\n默认移动至 inbox，按住 Ctrl 复制"
                : "拖入文件或文件夹到此\n默认复制至 inbox，按住 Ctrl 移动";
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
            NativeMethods.EnableDarkGlassFrame(_hwnd);
            ApplyCurrentBackdrop(false);
            NativeMethods.AttachToDesktop(_hwnd);
            NativeMethods.RegisterHotKey(_hwnd, HotkeyId, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_Q);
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

            if (msg == NativeMethods.WM_ERASEBKGND)
            {
                handled = true;
                return new IntPtr(1);
            }

            if (msg == NativeMethods.WM_NCCALCSIZE && wParam != IntPtr.Zero)
            {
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

            if (msg == NativeMethods.WM_ENTERSIZEMOVE)
            {
                _isResizingOrMoving = true;
                ApplyCurrentBackdrop(true);
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_EXITSIZEMOVE)
            {
                _isResizingOrMoving = false;
                ApplyCurrentBackdrop(false);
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
                    NativeMethods.DetachAndTopmost(_hwnd);
                    Activate();
                    _todoInput.Focus();
                }
                else
                {
                    NativeMethods.AttachToDesktop(_hwnd);
                }
            }
            UpdateModeVisuals();
        }

        private void UpdateModeVisuals()
        {
            _modeDot.Fill = _isTopmost ? BrushAccent : CreateBrush(140, 230, 230, 230);
            _blurBtn.Content = _config.BlurMode == "acrylic" ? "磨" : "轻";
            _blurBtn.Foreground = _config.BlurMode == "acrylic" ? BrushAccent : BrushTextSecondary;
            _pinBtn.Foreground = _isTopmost ? BrushAccent : BrushTextSecondary;
            _lockBtn.Foreground = _config.IsLocked ? BrushAccent : BrushTextSecondary;
        }

        private void AdjustAlpha(int delta)
        {
            int next = Math.Max(16, Math.Min(216, _config.TintAlpha + delta));
            if (next == _config.TintAlpha)
            {
                return;
            }
            _config.TintAlpha = next;
            ApplyCurrentBackdrop(_isResizingOrMoving);
            UpdateAlphaVisual();
            ScheduleConfigSave();
        }

        private void UpdateAlphaVisual()
        {
            int pct = (int)Math.Round(_config.TintAlpha / 255.0 * 100.0);
            _alphaLabel.Text = string.Format("{0}%", pct);
        }

        private void ApplyCurrentBackdrop(bool dragFallback)
        {
            if (_rootBorder != null)
            {
                _rootBorder.Background = CreateBrush((byte)_config.TintAlpha, (byte)_config.BaseR, (byte)_config.BaseG, (byte)_config.BaseB);
            }
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }
            bool useAcrylic = !dragFallback && _config.BlurMode == "acrylic";
            NativeMethods.ApplyBackdrop(_hwnd, useAcrylic);
        }

        private void FlushNotes()
        {
            try
            {
                _store.SaveNotes(_notesBox.Text);
                _notesStatusText.Text = "已保存";
            }
            catch (Exception ex)
            {
                _store.LogError(ex);
                _notesStatusText.Text = "保存失败";
            }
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

            if (_todoRow.ActualHeight > 0 && _notesRow.ActualHeight > 0 && _inboxRow.ActualHeight > 0)
            {
                _config.TodoRowRatio = _todoRow.ActualHeight;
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

        private static Border CreateSectionCard()
        {
            Border card = new Border();
            card.Background = BrushCardBg;
            card.BorderBrush = BrushCardBorder;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(8);
            card.Padding = new Thickness(10, 8, 10, 8);
            return card;
        }

        private static TextBlock CreateSectionTitle(string text)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 12.5;
            tb.FontWeight = FontWeights.SemiBold;
            tb.Foreground = BrushTextPrimary;
            return tb;
        }

        private static Button CreateIconButton(string glyph, string tooltip)
        {
            Button btn = new Button();
            btn.Content = glyph;
            btn.Width = 22;
            btn.Height = 22;
            btn.FontSize = 11;
            btn.Foreground = BrushTextSecondary;
            btn.Background = BrushTransparent;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.Template = CreateFlatButtonTemplate(new CornerRadius(4));
            return btn;
        }

        private static Button CreateTextLinkButton(string text, string tooltip)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontSize = 10.5;
            btn.Foreground = BrushTextMuted;
            btn.Background = BrushTransparent;
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(5, 1, 5, 1);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.Template = CreateFlatButtonTemplate(new CornerRadius(4));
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
