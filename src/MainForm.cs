using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace LiteStart
{
    internal sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly TrayAppContext _appContext;
        private readonly AppConfig _config;
        private List<StartupItem> _allItems;
        private bool _suppressUiEvents;
        private bool _suppressNextItemCheck;
        private long _lastScanElapsedMs;

        // UI Controls
        private Panel _topPanel;
        private Panel _barPanel;
        private Panel _bottomPanel;

        private Label _lblSummary;
        private Label _lblBreakdown;
        private Label _lblMemory;
        private Label _lblAdminStatus;
        private Button _btnElevate;

        private ComboBox _cmbFilter;
        private TextBox _txtSearch;
        private Button _btnEnable;
        private Button _btnDisable;
        private Button _btnAdd;
        private Button _btnCleanInvalid;
        private Button _btnRefresh;

        private BufferedListView _listItems;
        private ImageList _itemImageList;
        private readonly List<Bitmap> _iconBitmaps = new List<Bitmap>();
        private readonly Dictionary<string, int> _iconIndexMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private ListViewGroup _grpRegistry;
        private ListViewGroup _grpFolder;
        private ListViewGroup _grpTask;
        private ListViewGroup _grpUwp;

        private CheckBox _chkShowSystemTasks;
        private CheckBox _chkCloseToTray;
        private CheckBox _chkMonitorNew;
        private CheckBox _chkAutoStart;
        private CheckBox _chkBalloon;
        private Button _btnExport;
        private Button _btnHistory;

        private Label _lblStatus;
        private System.Windows.Forms.Timer _memRefreshTimer;

        private ContextMenuStrip _itemMenu;
        private ToolStripMenuItem _miToggle;
        private ToolStripMenuItem _miDetails;
        private ToolStripMenuItem _miRunNow;
        private ToolStripMenuItem _miOpenFile;
        private ToolStripMenuItem _miOpenSource;
        private ToolStripMenuItem _miCopyCmd;
        private ToolStripMenuItem _miEdit;
        private ToolStripMenuItem _miDelete;

        public MainForm(TrayAppContext appContext, AppConfig config)
        {
            _appContext = appContext;
            _config = config;
            _allItems = new List<StartupItem>();

            Text = "LiteStart 轻启 · 轻量低占用开机自启管理";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(1020, 650);
            MinimumSize = new Size(920, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(247, 249, 252);
            ShowIcon = true;
            ShowInTaskbar = true;
            KeyPreview = true;
            Icon = IconFactory.GetWindowIcon();

            BuildLayout();
            SyncConfigToControls();
            UpdateMemoryAndAdminBanner();

            _memRefreshTimer = new System.Windows.Forms.Timer();
            _memRefreshTimer.Interval = 3000;
            _memRefreshTimer.Tick += delegate { UpdateMemoryAndAdminBanner(); };
            _memRefreshTimer.Start();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            RefreshStartupItems(true);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                RefreshStartupItems(false);
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.F)
            {
                _txtSearch.Focus();
                _txtSearch.SelectAll();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        private void BuildLayout()
        {
            SuspendLayout();

            // Top summary panel
            _topPanel = new Panel();
            _topPanel.Dock = DockStyle.Top;
            _topPanel.Width = ClientSize.Width;
            _topPanel.Height = 64;
            _topPanel.BackColor = Color.White;
            _topPanel.SizeChanged += delegate { LayoutHeader(); };
            _topPanel.VisibleChanged += delegate { LayoutHeader(); };

            _lblSummary = new Label();
            _lblSummary.Text = "正在扫描开机启动项...";
            _lblSummary.Font = new Font("Microsoft YaHei UI", 12.5F, FontStyle.Bold);
            _lblSummary.ForeColor = Color.FromArgb(14, 108, 178);
            _lblSummary.Location = new Point(14, 10);
            _lblSummary.Size = new Size(460, 26);

            _lblBreakdown = new Label();
            _lblBreakdown.Text = "支持注册表、启动文件夹、计划任务与商店应用";
            _lblBreakdown.ForeColor = Color.DimGray;
            _lblBreakdown.Location = new Point(16, 37);
            _lblBreakdown.Size = new Size(520, 20);

            _lblMemory = new Label();
            _lblMemory.Text = "内存占用: --";
            _lblMemory.ForeColor = Color.FromArgb(16, 138, 118);
            _lblMemory.TextAlign = ContentAlignment.MiddleRight;
            _lblMemory.Size = new Size(210, 20);

            _lblAdminStatus = new Label();
            _lblAdminStatus.Text = "权限: 普通用户";
            _lblAdminStatus.ForeColor = Color.DimGray;
            _lblAdminStatus.TextAlign = ContentAlignment.MiddleRight;
            _lblAdminStatus.Size = new Size(210, 20);

            _btnElevate = new Button();
            _btnElevate.Text = "管理员提权";
            _btnElevate.FlatStyle = FlatStyle.System;
            _btnElevate.Size = new Size(108, 30);
            _btnElevate.Click += OnElevateClick;

            _topPanel.Controls.Add(_lblSummary);
            _topPanel.Controls.Add(_lblBreakdown);
            _topPanel.Controls.Add(_lblMemory);
            _topPanel.Controls.Add(_lblAdminStatus);
            _topPanel.Controls.Add(_btnElevate);

            // Toolbar panel
            _barPanel = new Panel();
            _barPanel.Dock = DockStyle.Top;
            _barPanel.Width = ClientSize.Width;
            _barPanel.Height = 46;
            _barPanel.BackColor = Color.FromArgb(241, 245, 249);
            _barPanel.SizeChanged += delegate { LayoutToolbar(); };
            _barPanel.VisibleChanged += delegate { LayoutToolbar(); };

            Label lblFilter = new Label();
            lblFilter.Text = "筛选:";
            lblFilter.Location = new Point(14, 14);
            lblFilter.Size = new Size(38, 20);

            _cmbFilter = new ComboBox();
            _cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbFilter.Location = new Point(54, 10);
            _cmbFilter.Size = new Size(124, 24);
            _cmbFilter.Items.AddRange(new object[]
            {
                "全部分类",
                "注册表自启",
                "启动文件夹",
                "计划任务",
                "商店应用",
                "仅已启用",
                "仅已禁用",
                "异常/失效项"
            });
            _cmbFilter.SelectedIndex = 0;
            _cmbFilter.SelectedIndexChanged += delegate { PopulateItemList(); };

            Label lblSearch = new Label();
            lblSearch.Text = "搜索:";
            lblSearch.Location = new Point(188, 14);
            lblSearch.Size = new Size(38, 20);

            _txtSearch = new TextBox();
            _txtSearch.Location = new Point(228, 11);
            _txtSearch.Size = new Size(210, 24);
            _txtSearch.TextChanged += delegate { PopulateItemList(); };

            _btnEnable = new Button();
            _btnEnable.Text = "启用";
            _btnEnable.Size = new Size(64, 28);
            _btnEnable.Click += delegate { SetSelectedItemsEnabled(true); };

            _btnDisable = new Button();
            _btnDisable.Text = "禁用";
            _btnDisable.Size = new Size(64, 28);
            _btnDisable.Click += delegate { SetSelectedItemsEnabled(false); };

            _btnAdd = new Button();
            _btnAdd.Text = "+ 添加自启";
            _btnAdd.BackColor = Color.FromArgb(14, 108, 178);
            _btnAdd.ForeColor = Color.White;
            _btnAdd.FlatStyle = FlatStyle.Flat;
            _btnAdd.FlatAppearance.BorderSize = 0;
            _btnAdd.Size = new Size(92, 28);
            _btnAdd.Click += OnAddClick;

            _btnCleanInvalid = new Button();
            _btnCleanInvalid.Text = "清理失效项";
            _btnCleanInvalid.Size = new Size(92, 28);
            _btnCleanInvalid.Click += OnCleanInvalidClick;

            _btnRefresh = new Button();
            _btnRefresh.Text = "刷新";
            _btnRefresh.BackColor = Color.FromArgb(16, 148, 128);
            _btnRefresh.ForeColor = Color.White;
            _btnRefresh.FlatStyle = FlatStyle.Flat;
            _btnRefresh.FlatAppearance.BorderSize = 0;
            _btnRefresh.Size = new Size(74, 28);
            _btnRefresh.Click += delegate { RefreshStartupItems(false); };

            _barPanel.Controls.Add(lblFilter);
            _barPanel.Controls.Add(_cmbFilter);
            _barPanel.Controls.Add(lblSearch);
            _barPanel.Controls.Add(_txtSearch);
            _barPanel.Controls.Add(_btnEnable);
            _barPanel.Controls.Add(_btnDisable);
            _barPanel.Controls.Add(_btnAdd);
            _barPanel.Controls.Add(_btnCleanInvalid);
            _barPanel.Controls.Add(_btnRefresh);

            // Bottom settings & status panel
            _bottomPanel = new Panel();
            _bottomPanel.Dock = DockStyle.Bottom;
            _bottomPanel.Width = ClientSize.Width;
            _bottomPanel.Height = 82;
            _bottomPanel.BackColor = Color.White;
            _bottomPanel.SizeChanged += delegate { LayoutBottomPanel(); };
            _bottomPanel.VisibleChanged += delegate { LayoutBottomPanel(); };

            _chkShowSystemTasks = new CheckBox();
            _chkShowSystemTasks.Text = "显示系统计划任务";
            _chkShowSystemTasks.Location = new Point(14, 12);
            _chkShowSystemTasks.Size = new Size(134, 22);
            _chkShowSystemTasks.CheckedChanged += OnShowSystemTasksChanged;

            _chkCloseToTray = new CheckBox();
            _chkCloseToTray.Text = "关闭窗口驻留托盘(极低占用)";
            _chkCloseToTray.Location = new Point(152, 12);
            _chkCloseToTray.Size = new Size(196, 22);
            _chkCloseToTray.CheckedChanged += OnSettingsChanged;

            _chkMonitorNew = new CheckBox();
            _chkMonitorNew.Text = "新自启项监控(0% CPU)";
            _chkMonitorNew.Location = new Point(352, 12);
            _chkMonitorNew.Size = new Size(162, 22);
            _chkMonitorNew.CheckedChanged += OnMonitorNewChanged;

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "开机静默自启";
            _chkAutoStart.Location = new Point(518, 12);
            _chkAutoStart.Size = new Size(110, 22);
            _chkAutoStart.CheckedChanged += OnAutoStartChanged;

            _chkBalloon = new CheckBox();
            _chkBalloon.Text = "托盘通知";
            _chkBalloon.Location = new Point(632, 12);
            _chkBalloon.Size = new Size(84, 22);
            _chkBalloon.CheckedChanged += OnSettingsChanged;

            _btnExport = new Button();
            _btnExport.Text = "导出备份...";
            _btnExport.Size = new Size(88, 26);
            _btnExport.Click += OnExportClick;

            _btnHistory = new Button();
            _btnHistory.Text = "操作记录";
            _btnHistory.Size = new Size(84, 26);
            _btnHistory.Click += OnHistoryClick;

            _lblStatus = new Label();
            _lblStatus.Text = "就绪 — 勾选或取消勾选即可启用/禁用启动项，双击条目可查看详情。";
            _lblStatus.ForeColor = Color.FromArgb(55, 65, 81);
            _lblStatus.Location = new Point(14, 48);
            _lblStatus.Size = new Size(900, 20);

            _bottomPanel.Controls.Add(_chkShowSystemTasks);
            _bottomPanel.Controls.Add(_chkCloseToTray);
            _bottomPanel.Controls.Add(_chkMonitorNew);
            _bottomPanel.Controls.Add(_chkAutoStart);
            _bottomPanel.Controls.Add(_chkBalloon);
            _bottomPanel.Controls.Add(_btnExport);
            _bottomPanel.Controls.Add(_btnHistory);
            _bottomPanel.Controls.Add(_lblStatus);

            // ListView
            int iconSize = IconFactory.GetListIconSize();
            _itemImageList = new ImageList();
            _itemImageList.ColorDepth = ColorDepth.Depth32Bit;
            _itemImageList.ImageSize = new Size(iconSize, iconSize);
            IntPtr unusedHandle = _itemImageList.Handle;
            EnsureBaseIcons();

            _listItems = new BufferedListView();
            _listItems.Dock = DockStyle.Fill;
            _listItems.View = View.Details;
            _listItems.CheckBoxes = true;
            _listItems.FullRowSelect = true;
            _listItems.GridLines = true;
            _listItems.ShowGroups = true;
            _listItems.BorderStyle = BorderStyle.None;
            _listItems.SmallImageList = _itemImageList;
            _listItems.Columns.Add("启动项名称", 240);
            _listItems.Columns.Add("状态", 88);
            _listItems.Columns.Add("来源", 145);
            _listItems.Columns.Add("发布者 / 说明", 210);
            _listItems.Columns.Add("启动命令与路径", 305);

            _grpRegistry = new ListViewGroup("注册表自启", HorizontalAlignment.Left);
            _grpFolder = new ListViewGroup("启动文件夹", HorizontalAlignment.Left);
            _grpTask = new ListViewGroup("计划任务自启", HorizontalAlignment.Left);
            _grpUwp = new ListViewGroup("微软商店应用自启", HorizontalAlignment.Left);
            _listItems.Groups.Add(_grpRegistry);
            _listItems.Groups.Add(_grpFolder);
            _listItems.Groups.Add(_grpTask);
            _listItems.Groups.Add(_grpUwp);

            _listItems.MouseDown += OnListMouseDown;
            _listItems.ItemCheck += OnListItemCheck;
            _listItems.MouseDoubleClick += OnListMouseDoubleClick;
            _listItems.KeyDown += OnListKeyDown;

            BuildContextMenu();
            _listItems.ContextMenuStrip = _itemMenu;

            Controls.Add(_listItems);
            Controls.Add(_barPanel);
            Controls.Add(_topPanel);
            Controls.Add(_bottomPanel);

            ResumeLayout(false);
            LayoutHeader();
            LayoutToolbar();
            LayoutBottomPanel();
        }

        private void LayoutHeader()
        {
            if (_topPanel == null || _lblMemory == null || _lblAdminStatus == null || _btnElevate == null || _lblSummary == null || _lblBreakdown == null)
            {
                return;
            }
            int w = _topPanel.ClientSize.Width;
            int rightEdge = w - 14;
            if (!ConfigStore.IsAdministrator())
            {
                _btnElevate.Location = new Point(rightEdge - _btnElevate.Width, 17);
                rightEdge = _btnElevate.Left - 12;
            }
            _lblMemory.Location = new Point(rightEdge - _lblMemory.Width, 12);
            _lblAdminStatus.Location = new Point(rightEdge - _lblAdminStatus.Width, 36);

            int leftMax = Math.Max(220, _lblMemory.Left - 24);
            _lblSummary.Width = leftMax;
            _lblBreakdown.Width = leftMax;
        }

        private void LayoutToolbar()
        {
            if (_barPanel == null || _btnRefresh == null || _btnCleanInvalid == null || _btnAdd == null || _btnDisable == null || _btnEnable == null || _txtSearch == null)
            {
                return;
            }
            int w = _barPanel.ClientSize.Width;
            int x = w - 14;

            x -= _btnRefresh.Width;
            _btnRefresh.Location = new Point(x, 9);

            x -= 8 + _btnCleanInvalid.Width;
            _btnCleanInvalid.Location = new Point(x, 9);

            x -= 8 + _btnAdd.Width;
            _btnAdd.Location = new Point(x, 9);

            x -= 8 + _btnDisable.Width;
            _btnDisable.Location = new Point(x, 9);

            x -= 6 + _btnEnable.Width;
            _btnEnable.Location = new Point(x, 9);

            int searchWidth = Math.Max(110, x - 12 - _txtSearch.Left);
            _txtSearch.Width = Math.Min(260, searchWidth);
        }

        private void LayoutBottomPanel()
        {
            if (_bottomPanel == null || _btnHistory == null || _btnExport == null || _lblStatus == null)
            {
                return;
            }
            int w = _bottomPanel.ClientSize.Width;
            int rightEdge = w - 14;

            _btnHistory.Location = new Point(rightEdge - _btnHistory.Width, 10);
            _btnExport.Location = new Point(_btnHistory.Left - 8 - _btnExport.Width, 10);

            _lblStatus.Width = Math.Max(200, rightEdge - _lblStatus.Left);
        }

        private void BuildContextMenu()
        {
            _itemMenu = new ContextMenuStrip();

            _miToggle = new ToolStripMenuItem("启用 / 禁用");
            _miToggle.Font = new Font(_miToggle.Font, FontStyle.Bold);
            _miToggle.Click += OnContextToggleClick;

            _miDetails = new ToolStripMenuItem("查看详情");
            _miDetails.Click += delegate { ShowSelectedDetail(); };

            _miRunNow = new ToolStripMenuItem("立即运行此程序");
            _miRunNow.Click += OnRunNowClick;

            _miOpenFile = new ToolStripMenuItem("打开文件所在位置");
            _miOpenFile.Click += OnOpenFileLocationClick;

            _miOpenSource = new ToolStripMenuItem("定位来源 (注册表/文件夹)");
            _miOpenSource.Click += OnOpenSourceLocationClick;

            _miCopyCmd = new ToolStripMenuItem("复制启动命令");
            _miCopyCmd.Click += OnCopyCommandClick;

            _miEdit = new ToolStripMenuItem("编辑注册表启动项...");
            _miEdit.Click += OnEditItemClick;

            _miDelete = new ToolStripMenuItem("删除启动项");
            _miDelete.Click += OnDeleteSelectedClick;

            _itemMenu.Items.Add(_miToggle);
            _itemMenu.Items.Add(_miDetails);
            _itemMenu.Items.Add(new ToolStripSeparator());
            _itemMenu.Items.Add(_miRunNow);
            _itemMenu.Items.Add(_miOpenFile);
            _itemMenu.Items.Add(_miOpenSource);
            _itemMenu.Items.Add(_miCopyCmd);
            _itemMenu.Items.Add(new ToolStripSeparator());
            _itemMenu.Items.Add(_miEdit);
            _itemMenu.Items.Add(_miDelete);

            _itemMenu.Opening += delegate
            {
                bool hasSel = _listItems.SelectedItems.Count > 0;
                bool single = _listItems.SelectedItems.Count == 1;
                StartupItem item = single ? (_listItems.SelectedItems[0].Tag as StartupItem) : null;

                _miToggle.Enabled = hasSel;
                _miDetails.Enabled = single;
                _miRunNow.Enabled = single && item != null && item.Category != StartupCategory.UwpApp && item.FileExists;
                _miOpenFile.Enabled = single && item != null && !string.IsNullOrEmpty(item.ExecutablePath);
                _miOpenSource.Enabled = single && item != null && item.Category != StartupCategory.UwpApp;
                _miCopyCmd.Enabled = single && item != null && !string.IsNullOrEmpty(item.CommandLine);
                _miEdit.Enabled = single && item != null && item.Category == StartupCategory.Registry;
                _miDelete.Enabled = hasSel;

                if (single && item != null)
                {
                    _miToggle.Text = item.Enabled ? "禁用 \"" + item.Name + "\"" : "启用 \"" + item.Name + "\"";
                }
                else
                {
                    _miToggle.Text = "切换启用/禁用";
                }
            };
        }

        private void SyncConfigToControls()
        {
            _suppressUiEvents = true;
            _chkShowSystemTasks.Checked = _config.ShowSystemScheduledTasks;
            _chkCloseToTray.Checked = _config.CloseToTray;
            _chkMonitorNew.Checked = _config.MonitorNewStartups;
            _chkAutoStart.Checked = _config.AutoStartWithWindows;
            _chkBalloon.Checked = _config.ShowTrayNotifications;
            _suppressUiEvents = false;
        }

        private void UpdateMemoryAndAdminBanner()
        {
            try
            {
                using (Process proc = Process.GetCurrentProcess())
                {
                    _lblMemory.Text = "内存占用: " + ConfigStore.FormatBytes(proc.WorkingSet64);
                }
            }
            catch
            {
                _lblMemory.Text = "内存占用: --";
            }

            bool isAdmin = ConfigStore.IsAdministrator();
            _lblAdminStatus.Text = isAdmin ? "权限: 管理员 (全量管理)" : "权限: 普通用户";
            _btnElevate.Visible = !isAdmin;
            LayoutHeader();
        }

        public void RefreshStartupItems(bool initialLoad)
        {
            Stopwatch sw = Stopwatch.StartNew();
            _allItems = StartupEngine.ScanAll(_config.ShowSystemScheduledTasks);
            sw.Stop();
            _lastScanElapsedMs = sw.ElapsedMilliseconds;

            PopulateItemList(!initialLoad);
            UpdateSummaryHeader();

            if (!initialLoad)
            {
                _lblStatus.Text = string.Format("刷新完成：共检测到 {0} 个启动项（耗时 {1} ms）。", _allItems.Count, _lastScanElapsedMs);
            }
            else
            {
                _lblStatus.Text = string.Format("就绪 — 共检测到 {0} 个开机启动项（耗时 {1} ms），勾选或取消勾选即可启停。", _allItems.Count, _lastScanElapsedMs);
            }

            _appContext.TrimMemory();
            UpdateMemoryAndAdminBanner();
        }

        private void PopulateItemList()
        {
            PopulateItemList(false);
        }

        private void PopulateItemList(bool resetIcons)
        {
            _suppressUiEvents = true;
            _listItems.BeginUpdate();
            try
            {
                _listItems.Items.Clear();
                if (resetIcons && _itemImageList != null)
                {
                    ResetImageList();
                }
                string keyword = (_txtSearch.Text ?? string.Empty).Trim().ToLowerInvariant();
                int filterIdx = _cmbFilter.SelectedIndex;

                for (int i = 0; i < _allItems.Count; i++)
                {
                    StartupItem item = _allItems[i];
                    if (!MatchesFilter(item, filterIdx, keyword))
                    {
                        continue;
                    }

                    ListViewItem lvi = new ListViewItem(item.Name);
                    lvi.Checked = item.Enabled;
                    lvi.ImageIndex = ResolveItemImageIndex(item);
                    lvi.Tag = item;
                    lvi.Group = ResolveGroup(item.Category);
                    lvi.SubItems.Add(FormatItemStatus(item));
                    lvi.SubItems.Add(item.SourceLabel);
                    lvi.SubItems.Add(FormatPublisherAndDesc(item));
                    lvi.SubItems.Add(item.CommandLine);
                    ApplyRowStyle(lvi, item);
                    _listItems.Items.Add(lvi);
                }
            }
            finally
            {
                _listItems.EndUpdate();
                _suppressUiEvents = false;
            }
        }

        private bool MatchesFilter(StartupItem item, int filterIdx, string keyword)
        {
            if (filterIdx == 1 && item.Category != StartupCategory.Registry) return false;
            if (filterIdx == 2 && item.Category != StartupCategory.StartupFolder) return false;
            if (filterIdx == 3 && item.Category != StartupCategory.ScheduledTask) return false;
            if (filterIdx == 4 && item.Category != StartupCategory.UwpApp) return false;
            if (filterIdx == 5 && !item.Enabled) return false;
            if (filterIdx == 6 && item.Enabled) return false;
            if (filterIdx == 7 && item.FileExists) return false;

            if (keyword.Length > 0)
            {
                bool match =
                    (!string.IsNullOrEmpty(item.Name) && item.Name.ToLowerInvariant().IndexOf(keyword, StringComparison.Ordinal) >= 0) ||
                    (!string.IsNullOrEmpty(item.Publisher) && item.Publisher.ToLowerInvariant().IndexOf(keyword, StringComparison.Ordinal) >= 0) ||
                    (!string.IsNullOrEmpty(item.Description) && item.Description.ToLowerInvariant().IndexOf(keyword, StringComparison.Ordinal) >= 0) ||
                    (!string.IsNullOrEmpty(item.CommandLine) && item.CommandLine.ToLowerInvariant().IndexOf(keyword, StringComparison.Ordinal) >= 0) ||
                    (!string.IsNullOrEmpty(item.SourceLabel) && item.SourceLabel.ToLowerInvariant().IndexOf(keyword, StringComparison.Ordinal) >= 0);
                if (!match)
                {
                    return false;
                }
            }
            return true;
        }

        private ListViewGroup ResolveGroup(StartupCategory category)
        {
            switch (category)
            {
                case StartupCategory.Registry: return _grpRegistry;
                case StartupCategory.StartupFolder: return _grpFolder;
                case StartupCategory.ScheduledTask: return _grpTask;
                default: return _grpUwp;
            }
        }

        private static string FormatItemStatus(StartupItem item)
        {
            if (!item.FileExists)
            {
                return item.Enabled ? "启用(缺失)" : "禁用(缺失)";
            }
            if (item.PolicyLocked)
            {
                return item.Enabled ? "启用(锁定)" : "禁用(锁定)";
            }
            return item.Enabled ? "已启用" : "已禁用";
        }

        private static string FormatPublisherAndDesc(StartupItem item)
        {
            string pub = item.Publisher ?? string.Empty;
            string desc = item.Description ?? string.Empty;
            string text;
            if (pub.Length > 0 && desc.Length > 0 && !string.Equals(pub, desc, StringComparison.OrdinalIgnoreCase))
            {
                text = pub + " - " + desc;
            }
            else if (desc.Length > 0)
            {
                text = desc;
            }
            else if (pub.Length > 0)
            {
                text = pub;
            }
            else
            {
                text = "-";
            }

            if (item.IsSystemOrDriver)
            {
                text = "[系统/驱动] " + text;
            }
            return text;
        }

        private static void ApplyRowStyle(ListViewItem lvi, StartupItem item)
        {
            if (!item.FileExists)
            {
                lvi.ForeColor = Color.FromArgb(185, 28, 28);
            }
            else if (item.Enabled)
            {
                lvi.ForeColor = Color.FromArgb(17, 24, 39);
            }
            else
            {
                lvi.ForeColor = Color.FromArgb(107, 114, 128);
            }
        }

        private void UpdateSummaryHeader()
        {
            int total = _allItems.Count;
            int enabledCount = 0;
            int invalidCount = 0;
            int regCount = 0;
            int folderCount = 0;
            int taskCount = 0;
            int uwpCount = 0;

            for (int i = 0; i < total; i++)
            {
                StartupItem it = _allItems[i];
                if (it.Enabled) enabledCount++;
                if (!it.FileExists) invalidCount++;
                if (it.Category == StartupCategory.Registry) regCount++;
                else if (it.Category == StartupCategory.StartupFolder) folderCount++;
                else if (it.Category == StartupCategory.ScheduledTask) taskCount++;
                else if (it.Category == StartupCategory.UwpApp) uwpCount++;
            }

            string summary = string.Format("开机自启项: {0} 个已启用 / 共 {1} 个", enabledCount, total);
            if (invalidCount > 0)
            {
                summary += string.Format("  ({0} 个文件缺失)", invalidCount);
            }
            _lblSummary.Text = summary;
            _lblBreakdown.Text = string.Format(
                "注册表 {0} · 启动文件夹 {1} · 计划任务 {2} · 商店应用 {3} · 扫描耗时 {4} ms",
                regCount,
                folderCount,
                taskCount,
                uwpCount,
                _lastScanElapsedMs
            );

            _btnCleanInvalid.Text = invalidCount > 0
                ? string.Format("清理失效({0})", invalidCount)
                : "清理失效项";
        }

        private void OnListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Clicks >= 2)
            {
                _suppressNextItemCheck = true;
            }
        }

        private void OnListItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            if (_suppressNextItemCheck)
            {
                _suppressNextItemCheck = false;
                e.NewValue = e.CurrentValue;
                return;
            }
            if (e.Index < 0 || e.Index >= _listItems.Items.Count)
            {
                return;
            }

            ListViewItem lvi = _listItems.Items[e.Index];
            StartupItem item = lvi.Tag as StartupItem;
            if (item == null)
            {
                return;
            }

            bool targetEnabled = (e.NewValue == CheckState.Checked);
            if (item.Enabled == targetEnabled)
            {
                return;
            }

            StartupActionResult res = StartupEngine.SetEnabled(item, targetEnabled);
            if (res.Success)
            {
                lvi.SubItems[1].Text = FormatItemStatus(item);
                ApplyRowStyle(lvi, item);
                UpdateSummaryHeader();

                string act = targetEnabled ? "启用" : "禁用";
                ConfigStore.AppendHistory(_config, act, item.Name, item.SourceLabel, item.CommandLine);
                ConfigStore.Save(_config);
                _lblStatus.Text = string.Format("已{0} \"{1}\"。", act, item.Name);
            }
            else
            {
                e.NewValue = e.CurrentValue;
                HandleActionFailure(res);
            }
        }

        private void OnListMouseDoubleClick(object sender, MouseEventArgs e)
        {
            _suppressNextItemCheck = false;
            ShowSelectedDetail();
        }

        private void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                ShowSelectedDetail();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete)
            {
                OnDeleteSelectedClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
        }

        private void SetSelectedItemsEnabled(bool enable)
        {
            if (_listItems.SelectedItems.Count == 0)
            {
                _lblStatus.Text = "请先在列表中选中一个或多个启动项。";
                return;
            }

            int changed = 0;
            StartupActionResult lastFail = null;
            _suppressUiEvents = true;
            try
            {
                for (int i = 0; i < _listItems.SelectedItems.Count; i++)
                {
                    ListViewItem lvi = _listItems.SelectedItems[i];
                    StartupItem item = lvi.Tag as StartupItem;
                    if (item == null || item.Enabled == enable)
                    {
                        continue;
                    }
                    StartupActionResult res = StartupEngine.SetEnabled(item, enable);
                    if (res.Success)
                    {
                        changed++;
                        lvi.Checked = enable;
                        lvi.SubItems[1].Text = FormatItemStatus(item);
                        ApplyRowStyle(lvi, item);
                        ConfigStore.AppendHistory(_config, enable ? "启用" : "禁用", item.Name, item.SourceLabel, item.CommandLine);
                    }
                    else
                    {
                        lastFail = res;
                    }
                }
            }
            finally
            {
                _suppressUiEvents = false;
            }

            if (changed > 0)
            {
                ConfigStore.Save(_config);
                UpdateSummaryHeader();
                _lblStatus.Text = string.Format("已{0} {1} 个选中的启动项。", enable ? "启用" : "禁用", changed);
            }
            if (lastFail != null && !lastFail.Success)
            {
                HandleActionFailure(lastFail);
            }
        }

        private void OnContextToggleClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count == 0)
            {
                return;
            }
            StartupItem first = _listItems.SelectedItems[0].Tag as StartupItem;
            if (first == null)
            {
                return;
            }
            SetSelectedItemsEnabled(!first.Enabled);
        }

        private void ShowSelectedDetail()
        {
            if (_listItems.SelectedItems.Count != 1)
            {
                return;
            }
            StartupItem item = _listItems.SelectedItems[0].Tag as StartupItem;
            if (item == null)
            {
                return;
            }
            using (StartupDetailDialog dlg = new StartupDetailDialog(item))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OnAddClick(object sender, EventArgs e)
        {
            using (StartupEditDialog dlg = new StartupEditDialog(null))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                StartupActionResult res = StartupEngine.AddStartupItem(
                    dlg.ItemNameResult,
                    dlg.ExecutableOrCommandResult,
                    dlg.ArgumentsResult,
                    dlg.TargetResult
                );
                if (res.Success)
                {
                    ConfigStore.AppendHistory(
                        _config,
                        "添加",
                        dlg.ItemNameResult,
                        dlg.TargetResult.ToString(),
                        dlg.ExecutableOrCommandResult
                    );
                    ConfigStore.Save(_config);
                    RefreshStartupItems(false);
                    _lblStatus.Text = string.Format("已添加开机自启项 \"{0}\"。", dlg.ItemNameResult);
                }
                else
                {
                    HandleActionFailure(res);
                }
            }
        }

        private void OnEditItemClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count != 1)
            {
                return;
            }
            StartupItem item = _listItems.SelectedItems[0].Tag as StartupItem;
            if (item == null || item.Category != StartupCategory.Registry)
            {
                return;
            }

            using (StartupEditDialog dlg = new StartupEditDialog(item))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                StartupActionResult res = StartupEngine.EditRegistryItem(
                    item,
                    dlg.ItemNameResult,
                    dlg.ExecutableOrCommandResult
                );
                if (res.Success)
                {
                    ConfigStore.AppendHistory(
                        _config,
                        "编辑",
                        dlg.ItemNameResult,
                        item.SourceLabel,
                        dlg.ExecutableOrCommandResult
                    );
                    ConfigStore.Save(_config);
                    RefreshStartupItems(false);
                    _lblStatus.Text = string.Format("已更新启动项 \"{0}\"。", dlg.ItemNameResult);
                }
                else
                {
                    HandleActionFailure(res);
                }
            }
        }

        private void OnDeleteSelectedClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count == 0)
            {
                return;
            }

            int count = _listItems.SelectedItems.Count;
            string prompt = count == 1
                ? string.Format("确定永久删除启动项 \"{0}\" 吗？", (_listItems.SelectedItems[0].Tag as StartupItem).Name)
                : string.Format("确定永久删除选中的 {0} 个启动项吗？", count);

            if (MessageBox.Show(this, prompt, "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            int deleted = 0;
            StartupActionResult lastFail = null;
            for (int i = 0; i < _listItems.SelectedItems.Count; i++)
            {
                StartupItem item = _listItems.SelectedItems[i].Tag as StartupItem;
                if (item == null)
                {
                    continue;
                }
                StartupActionResult res = StartupEngine.DeleteItem(item);
                if (res.Success)
                {
                    deleted++;
                    ConfigStore.AppendHistory(_config, "删除", item.Name, item.SourceLabel, item.CommandLine);
                }
                else
                {
                    lastFail = res;
                }
            }

            if (deleted > 0)
            {
                ConfigStore.Save(_config);
                RefreshStartupItems(false);
                _lblStatus.Text = string.Format("已删除 {0} 个启动项。", deleted);
            }
            if (lastFail != null && !lastFail.Success)
            {
                HandleActionFailure(lastFail);
            }
        }

        private void OnCleanInvalidClick(object sender, EventArgs e)
        {
            List<StartupItem> invalid = new List<StartupItem>();
            for (int i = 0; i < _allItems.Count; i++)
            {
                if (!_allItems[i].FileExists)
                {
                    invalid.Add(_allItems[i]);
                }
            }

            if (invalid.Count == 0)
            {
                MessageBox.Show(this, "当前未检测到文件缺失的失效启动项，状态良好。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (InvalidItemsDialog dlg = new InvalidItemsDialog(invalid))
            {
                dlg.ShowDialog(this);
                if (dlg.DeletedCount > 0)
                {
                    for (int i = 0; i < dlg.DeletedItems.Count; i++)
                    {
                        StartupItem it = dlg.DeletedItems[i];
                        ConfigStore.AppendHistory(_config, "清理失效", it.Name, it.SourceLabel, it.CommandLine);
                    }
                    ConfigStore.Save(_config);
                    RefreshStartupItems(false);
                    _lblStatus.Text = string.Format("已清理 {0} 个失效启动项。", dlg.DeletedCount);
                }
                else if (dlg.NeedElevation && !ConfigStore.IsAdministrator())
                {
                    OfferElevation("清理系统级失效启动项需要管理员权限，是否以管理员身份重启？");
                }
            }
        }

        private void OnRunNowClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count != 1)
            {
                return;
            }
            StartupItem item = _listItems.SelectedItems[0].Tag as StartupItem;
            string err;
            if (!StartupEngine.LaunchItemNow(item, out err))
            {
                MessageBox.Show(this, "启动失败: " + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else
            {
                _lblStatus.Text = string.Format("已启动 \"{0}\"。", item.Name);
            }
        }

        private void OnOpenFileLocationClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count != 1)
            {
                return;
            }
            StartupItem item = _listItems.SelectedItems[0].Tag as StartupItem;
            if (!StartupEngine.OpenFileLocation(item))
            {
                MessageBox.Show(this, "未找到目标文件或目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OnOpenSourceLocationClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count != 1)
            {
                return;
            }
            StartupItem item = _listItems.SelectedItems[0].Tag as StartupItem;
            if (!StartupEngine.OpenSourceLocation(item))
            {
                MessageBox.Show(this, "无法定位该来源位置。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OnCopyCommandClick(object sender, EventArgs e)
        {
            if (_listItems.SelectedItems.Count != 1)
            {
                return;
            }
            StartupItem item = _listItems.SelectedItems[0].Tag as StartupItem;
            if (item != null && !string.IsNullOrEmpty(item.CommandLine))
            {
                Clipboard.SetText(item.CommandLine);
                _lblStatus.Text = "已复制启动命令到剪贴板。";
            }
        }

        private void OnShowSystemTasksChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            _config.ShowSystemScheduledTasks = _chkShowSystemTasks.Checked;
            ConfigStore.Save(_config);
            RefreshStartupItems(false);
        }

        private void OnMonitorNewChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            _config.MonitorNewStartups = _chkMonitorNew.Checked;
            _appContext.ApplyWatcherState(_config.MonitorNewStartups);
            ConfigStore.Save(_config);
            _appContext.UpdateTrayMenuPublic();
            _lblStatus.Text = _config.MonitorNewStartups
                ? "已开启新自启项监控（事件驱动 0% CPU 占用）。"
                : "已关闭新自启项监控。";
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            _config.CloseToTray = _chkCloseToTray.Checked;
            _config.ShowTrayNotifications = _chkBalloon.Checked;
            ConfigStore.Save(_config);
            _appContext.UpdateTrayMenuPublic();
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            bool target = _chkAutoStart.Checked;
            if (ConfigStore.SetAutoStart(target))
            {
                _config.AutoStartWithWindows = target;
                ConfigStore.Save(_config);
                _appContext.UpdateTrayMenuPublic();
            }
            else
            {
                _suppressUiEvents = true;
                _chkAutoStart.Checked = !target;
                _suppressUiEvents = false;
                MessageBox.Show(this, "写入开机自启注册表失败。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnExportClick(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出开机自启项备份快照";
                sfd.Filter = "备份文件 (*.ini;*.txt)|*.ini;*.txt|所有文件 (*.*)|*.*";
                sfd.FileName = "LiteStart_Backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".ini";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        StartupEngine.ExportBackupToFile(_allItems, sfd.FileName);
                        _lblStatus.Text = "已导出备份快照: " + sfd.FileName;
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "导出失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void OnHistoryClick(object sender, EventArgs e)
        {
            using (HistoryDialog dlg = new HistoryDialog(_config.History))
            {
                dlg.ShowDialog(this);
                if (dlg.Cleared)
                {
                    _config.History.Clear();
                    ConfigStore.Save(_config);
                }
            }
        }

        private void OnElevateClick(object sender, EventArgs e)
        {
            if (ConfigStore.RestartAsAdministrator(string.Empty))
            {
                _appContext.ExitApplication();
            }
        }

        private void HandleActionFailure(StartupActionResult res)
        {
            if (res.RequiresElevation && !ConfigStore.IsAdministrator())
            {
                OfferElevation(res.ErrorMessage + "\n\n是否立即以管理员权限重新启动 LiteStart？");
            }
            else
            {
                MessageBox.Show(this, res.ErrorMessage, "操作未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OfferElevation(string message)
        {
            if (MessageBox.Show(this, message, "需要管理员权限", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                if (ConfigStore.RestartAsAdministrator(string.Empty))
                {
                    _appContext.ExitApplication();
                }
            }
        }

        public void SyncExternalConfigAndRefresh()
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || Disposing)
                    {
                        return;
                    }
                    SyncConfigToControls();
                    RefreshStartupItems(false);
                }));
            }
            catch
            {
                // Ignore if closing
            }
        }

        private void ResetImageList()
        {
            if (_itemImageList == null)
            {
                return;
            }
            _itemImageList.Images.Clear();
            _iconIndexMap.Clear();
            DisposeIconBitmaps();
            EnsureBaseIcons();
        }

        private void DisposeIconBitmaps()
        {
            for (int i = 0; i < _iconBitmaps.Count; i++)
            {
                try
                {
                    _iconBitmaps[i].Dispose();
                }
                catch
                {
                    // Ignore bitmap dispose failure
                }
            }
            _iconBitmaps.Clear();
        }

        private int AddTrackedIcon(string cacheKey, Bitmap bmp)
        {
            if (bmp == null || _itemImageList == null)
            {
                return 0;
            }
            _iconBitmaps.Add(bmp);
            _itemImageList.Images.Add(bmp);
            int idx = _itemImageList.Images.Count - 1;
            _iconIndexMap[cacheKey] = idx;
            return idx;
        }

        private void EnsureBaseIcons()
        {
            if (_itemImageList == null)
            {
                return;
            }
            int sz = _itemImageList.ImageSize.Width;
            if (!_iconIndexMap.ContainsKey("__default"))
            {
                AddTrackedIcon("__default", IconFactory.CreateFallbackAppBitmap(sz));
            }
            if (!_iconIndexMap.ContainsKey("__missing"))
            {
                AddTrackedIcon("__missing", IconFactory.CreateMissingFileBitmap(sz));
            }
            if (!_iconIndexMap.ContainsKey("__uwp"))
            {
                AddTrackedIcon("__uwp", IconFactory.CreateUwpFallbackBitmap(sz));
            }
        }

        private int ResolveItemImageIndex(StartupItem item)
        {
            if (item == null || _itemImageList == null)
            {
                return 0;
            }
            if (!item.FileExists)
            {
                int missingIdx;
                return _iconIndexMap.TryGetValue("__missing", out missingIdx) ? missingIdx : 1;
            }

            string cacheKey;
            if (item.Category == StartupCategory.UwpApp)
            {
                cacheKey = "uwp:" + item.LocationPath;
            }
            else if (!string.IsNullOrEmpty(item.ExecutablePath))
            {
                cacheKey = "exe:" + item.ExecutablePath.ToLowerInvariant();
            }
            else
            {
                return 0;
            }

            int cachedIdx;
            if (_iconIndexMap.TryGetValue(cacheKey, out cachedIdx))
            {
                return cachedIdx;
            }

            Bitmap extracted = IconFactory.ExtractItemIconBitmap(item, _itemImageList.ImageSize.Width);
            if (extracted != null)
            {
                return AddTrackedIcon(cacheKey, extracted);
            }

            if (item.Category == StartupCategory.UwpApp)
            {
                int uwpIdx;
                return _iconIndexMap.TryGetValue("__uwp", out uwpIdx) ? uwpIdx : 2;
            }
            return 0;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_memRefreshTimer != null)
            {
                _memRefreshTimer.Stop();
                _memRefreshTimer.Dispose();
                _memRefreshTimer = null;
            }

            if (e.CloseReason == CloseReason.UserClosing &&
                !_config.CloseToTray &&
                !_config.MonitorNewStartups &&
                !_appContext.StartedInTrayMode)
            {
                base.OnFormClosing(e);
                _appContext.ExitApplication();
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_memRefreshTimer != null)
                {
                    _memRefreshTimer.Stop();
                    _memRefreshTimer.Dispose();
                    _memRefreshTimer = null;
                }
                if (_itemMenu != null)
                {
                    _itemMenu.Dispose();
                    _itemMenu = null;
                }
                if (_listItems != null && !_listItems.IsDisposed)
                {
                    _listItems.SmallImageList = null;
                }
            }

            base.Dispose(disposing);

            if (disposing)
            {
                if (_itemImageList != null)
                {
                    _itemImageList.Dispose();
                    _itemImageList = null;
                }
                _iconIndexMap.Clear();
                DisposeIconBitmaps();
                if (Icon != null)
                {
                    Icon oldIcon = Icon;
                    Icon = null;
                    oldIcon.Dispose();
                }
            }
        }
    }
}
