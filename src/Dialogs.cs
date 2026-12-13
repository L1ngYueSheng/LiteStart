using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LiteStart
{
    internal sealed class StartupEditDialog : Form
    {
        private readonly bool _isEditMode;
        private TextBox _txtName;
        private TextBox _txtCommandOrPath;
        private TextBox _txtArgs;
        private ComboBox _cmbTarget;
        private Button _btnBrowse;
        private Button _btnOk;
        private Button _btnCancel;

        public string ItemNameResult { get; private set; }
        public string ExecutableOrCommandResult { get; private set; }
        public string ArgumentsResult { get; private set; }
        public AddStartupTarget TargetResult { get; private set; }

        public StartupEditDialog(StartupItem editingItem)
        {
            _isEditMode = editingItem != null;
            Text = _isEditMode ? "编辑注册表启动项" : "添加开机自启项";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(520, _isEditMode ? 210 : 250);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            BuildUi(editingItem);
        }

        private void BuildUi(StartupItem editingItem)
        {
            Label lblName = new Label();
            lblName.Text = "名称:";
            lblName.Location = new Point(16, 20);
            lblName.Size = new Size(86, 22);

            _txtName = new TextBox();
            _txtName.Location = new Point(108, 17);
            _txtName.Size = new Size(392, 24);

            Label lblPath = new Label();
            lblPath.Text = _isEditMode ? "启动命令:" : "程序路径:";
            lblPath.Location = new Point(16, 56);
            lblPath.Size = new Size(86, 22);

            _txtCommandOrPath = new TextBox();
            _txtCommandOrPath.Location = new Point(108, 53);
            _txtCommandOrPath.Size = new Size(_isEditMode ? 392 : 306, 24);

            Controls.Add(lblName);
            Controls.Add(_txtName);
            Controls.Add(lblPath);
            Controls.Add(_txtCommandOrPath);

            int y = 92;
            if (!_isEditMode)
            {
                _btnBrowse = new Button();
                _btnBrowse.Text = "浏览...";
                _btnBrowse.Location = new Point(422, 52);
                _btnBrowse.Size = new Size(78, 26);
                _btnBrowse.Click += OnBrowseClick;
                Controls.Add(_btnBrowse);

                Label lblArgs = new Label();
                lblArgs.Text = "启动参数:";
                lblArgs.Location = new Point(16, y);
                lblArgs.Size = new Size(86, 22);

                _txtArgs = new TextBox();
                _txtArgs.Location = new Point(108, y - 3);
                _txtArgs.Size = new Size(392, 24);

                Label lblArgsTip = new Label();
                lblArgsTip.Text = "可选，例如 --minimized 或 --tray";
                lblArgsTip.ForeColor = Color.DimGray;
                lblArgsTip.Location = new Point(108, y + 25);
                lblArgsTip.Size = new Size(392, 18);

                Controls.Add(lblArgs);
                Controls.Add(_txtArgs);
                Controls.Add(lblArgsTip);
                y += 54;

                Label lblTarget = new Label();
                lblTarget.Text = "添加位置:";
                lblTarget.Location = new Point(16, y);
                lblTarget.Size = new Size(86, 22);

                _cmbTarget = new ComboBox();
                _cmbTarget.DropDownStyle = ComboBoxStyle.DropDownList;
                _cmbTarget.Location = new Point(108, y - 3);
                _cmbTarget.Size = new Size(392, 24);
                _cmbTarget.Items.Add("当前用户注册表 (HKCU Run，推荐)");
                _cmbTarget.Items.Add("系统全局注册表 (HKLM Run，需管理员权限)");
                _cmbTarget.Items.Add("当前用户启动文件夹 (生成 .lnk 快捷方式)");
                _cmbTarget.SelectedIndex = 0;

                Controls.Add(lblTarget);
                Controls.Add(_cmbTarget);
                y += 46;
            }
            else
            {
                Label lblLoc = new Label();
                lblLoc.Text = "所在位置:";
                lblLoc.Location = new Point(16, y);
                lblLoc.Size = new Size(86, 22);

                Label lblLocVal = new Label();
                lblLocVal.Text = editingItem.LocationPath;
                lblLocVal.ForeColor = Color.DimGray;
                lblLocVal.Location = new Point(108, y);
                lblLocVal.Size = new Size(392, 36);

                Controls.Add(lblLoc);
                Controls.Add(lblLocVal);

                _txtName.Text = editingItem.RawName;
                _txtCommandOrPath.Text = editingItem.CommandLine;
                y += 50;
            }

            _btnOk = new Button();
            _btnOk.Text = "确定";
            _btnOk.Location = new Point(328, y);
            _btnOk.Size = new Size(82, 28);
            _btnOk.Click += OnOkClick;

            _btnCancel = new Button();
            _btnCancel.Text = "取消";
            _btnCancel.Location = new Point(418, y);
            _btnCancel.Size = new Size(82, 28);
            _btnCancel.DialogResult = DialogResult.Cancel;

            Controls.Add(_btnOk);
            Controls.Add(_btnCancel);

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择开机自启程序";
                ofd.Filter = "可执行文件与脚本 (*.exe;*.bat;*.cmd;*.lnk;*.vbs;*.ps1)|*.exe;*.bat;*.cmd;*.lnk;*.vbs;*.ps1|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _txtCommandOrPath.Text = ofd.FileName;
                    if (string.IsNullOrEmpty(_txtName.Text.Trim()))
                    {
                        _txtName.Text = Path.GetFileNameWithoutExtension(ofd.FileName);
                    }
                }
            }
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            string name = _txtName.Text.Trim();
            string cmd = _txtCommandOrPath.Text.Trim();
            if (name.Length == 0)
            {
                MessageBox.Show(this, "请填写启动项名称。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtName.Focus();
                return;
            }
            if (cmd.Length == 0)
            {
                MessageBox.Show(this, _isEditMode ? "请填写启动命令。" : "请选择或填写程序路径。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtCommandOrPath.Focus();
                return;
            }

            ItemNameResult = name;
            ExecutableOrCommandResult = cmd;
            ArgumentsResult = _txtArgs != null ? _txtArgs.Text.Trim() : string.Empty;
            if (_cmbTarget != null)
            {
                if (_cmbTarget.SelectedIndex == 1)
                {
                    TargetResult = AddStartupTarget.RegistryMachineRun64;
                }
                else if (_cmbTarget.SelectedIndex == 2)
                {
                    TargetResult = AddStartupTarget.StartupFolderUser;
                }
                else
                {
                    TargetResult = AddStartupTarget.RegistryCurrentUserRun;
                }
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class StartupDetailDialog : Form
    {
        private readonly StartupItem _item;

        public StartupDetailDialog(StartupItem item)
        {
            _item = item;
            Text = "启动项详情 - " + item.Name;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(580, 390);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            BuildUi();
        }

        private void BuildUi()
        {
            int y = 16;
            AddFieldRow("显示名称:", _item.Name, ref y, 22);
            AddFieldRow("当前状态:", GetStatusDisplay(_item), ref y, 22);
            AddFieldRow("来源类型:", _item.SourceLabel + (string.IsNullOrEmpty(_item.TriggerNote) ? string.Empty : (" · " + _item.TriggerNote)), ref y, 22);
            AddFieldRow("发布厂商:", string.IsNullOrEmpty(_item.Publisher) ? "-" : _item.Publisher, ref y, 22);
            AddFieldRow("功能说明:", string.IsNullOrEmpty(_item.Description) ? "-" : _item.Description, ref y, 22);
            AddFieldRow("注册位置:", _item.LocationPath, ref y, 36);
            AddFieldRow("目标文件:", FormatExeStatus(_item), ref y, 36);
            AddFieldRow("完整命令:", _item.CommandLine, ref y, 54);

            int btnY = 344;
            Button btnOpenFile = new Button();
            btnOpenFile.Text = "打开文件位置";
            btnOpenFile.Location = new Point(16, btnY);
            btnOpenFile.Size = new Size(106, 28);
            btnOpenFile.Enabled = !string.IsNullOrEmpty(_item.ExecutablePath);
            btnOpenFile.Click += delegate
            {
                if (!StartupEngine.OpenFileLocation(_item))
                {
                    MessageBox.Show(this, "无法打开目标文件所在目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            Button btnOpenSource = new Button();
            btnOpenSource.Text = "定位来源";
            btnOpenSource.Location = new Point(130, btnY);
            btnOpenSource.Size = new Size(92, 28);
            btnOpenSource.Enabled = _item.Category != StartupCategory.UwpApp;
            btnOpenSource.Click += delegate
            {
                StartupEngine.OpenSourceLocation(_item);
            };

            Button btnCopy = new Button();
            btnCopy.Text = "复制命令";
            btnCopy.Location = new Point(230, btnY);
            btnCopy.Size = new Size(88, 28);
            btnCopy.Click += delegate
            {
                if (!string.IsNullOrEmpty(_item.CommandLine))
                {
                    Clipboard.SetText(_item.CommandLine);
                }
            };

            Button btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Location = new Point(484, btnY);
            btnClose.Size = new Size(80, 28);
            btnClose.DialogResult = DialogResult.OK;

            Controls.Add(btnOpenFile);
            Controls.Add(btnOpenSource);
            Controls.Add(btnCopy);
            Controls.Add(btnClose);
            AcceptButton = btnClose;
            CancelButton = btnClose;
        }

        private void AddFieldRow(string labelText, string valueText, ref int y, int height)
        {
            Label lbl = new Label();
            lbl.Text = labelText;
            lbl.ForeColor = Color.FromArgb(71, 85, 105);
            lbl.Location = new Point(16, y + 2);
            lbl.Size = new Size(82, 20);

            TextBox box = new TextBox();
            box.Text = valueText ?? string.Empty;
            box.ReadOnly = true;
            box.BackColor = Color.FromArgb(248, 250, 252);
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Location = new Point(102, y);
            box.Size = new Size(462, height);
            if (height > 26)
            {
                box.Multiline = true;
                box.ScrollBars = ScrollBars.Vertical;
            }

            Controls.Add(lbl);
            Controls.Add(box);
            y += height + 10;
        }

        private static string GetStatusDisplay(StartupItem item)
        {
            string baseState = item.Enabled ? "已启用" : "已禁用";
            if (!item.FileExists)
            {
                baseState += "（目标文件缺失）";
            }
            if (item.PolicyLocked)
            {
                baseState += "（系统策略锁定）";
            }
            if (item.IsSystemOrDriver)
            {
                baseState += "（系统或驱动组件）";
            }
            return baseState;
        }

        private static string FormatExeStatus(StartupItem item)
        {
            if (string.IsNullOrEmpty(item.ExecutablePath))
            {
                return item.Category == StartupCategory.UwpApp ? "由系统托管启动 (UWP)" : "-";
            }
            return item.ExecutablePath + (item.FileExists ? "  [存在]" : "  [文件不存在]");
        }
    }

    internal sealed class InvalidItemsDialog : Form
    {
        private readonly List<StartupItem> _invalidItems;
        private ListView _list;
        private Button _btnDelete;
        private Button _btnClose;

        public int DeletedCount { get; private set; }
        public bool NeedElevation { get; private set; }
        public List<StartupItem> DeletedItems { get; private set; }

        public InvalidItemsDialog(List<StartupItem> invalidItems)
        {
            _invalidItems = invalidItems ?? new List<StartupItem>();
            DeletedItems = new List<StartupItem>();

            Text = "清理失效启动项";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(740, 400);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            BuildUi();
        }

        private void BuildUi()
        {
            Label lblTip = new Label();
            lblTip.Text = "以下启动项指向的程序文件已不存在（通常为卸载软件后的残留项），请核对后勾选清理：";
            lblTip.Location = new Point(14, 12);
            lblTip.Size = new Size(712, 20);

            _list = new ListView();
            _list.Location = new Point(14, 38);
            _list.Size = new Size(712, 304);
            _list.View = View.Details;
            _list.CheckBoxes = true;
            _list.FullRowSelect = true;
            _list.GridLines = true;
            _list.Columns.Add("名称", 180);
            _list.Columns.Add("来源", 145);
            _list.Columns.Add("缺失的目标路径 / 命令", 360);

            for (int i = 0; i < _invalidItems.Count; i++)
            {
                StartupItem item = _invalidItems[i];
                ListViewItem lvi = new ListViewItem(item.Name);
                lvi.SubItems.Add(item.SourceLabel);
                lvi.SubItems.Add(item.CommandLine);
                lvi.Checked = item.Category != StartupCategory.UwpApp;
                lvi.Tag = item;
                _list.Items.Add(lvi);
            }

            _btnDelete = new Button();
            _btnDelete.Text = "删除所选失效项";
            _btnDelete.Location = new Point(510, 354);
            _btnDelete.Size = new Size(124, 30);
            _btnDelete.BackColor = Color.FromArgb(185, 28, 28);
            _btnDelete.ForeColor = Color.White;
            _btnDelete.FlatStyle = FlatStyle.Flat;
            _btnDelete.FlatAppearance.BorderSize = 0;
            _btnDelete.Click += OnDeleteCheckedClick;

            _btnClose = new Button();
            _btnClose.Text = "关闭";
            _btnClose.Location = new Point(642, 354);
            _btnClose.Size = new Size(84, 30);
            _btnClose.DialogResult = DialogResult.Cancel;

            Controls.Add(lblTip);
            Controls.Add(_list);
            Controls.Add(_btnDelete);
            Controls.Add(_btnClose);
            CancelButton = _btnClose;
        }

        private void OnDeleteCheckedClick(object sender, EventArgs e)
        {
            List<ListViewItem> checkedRows = new List<ListViewItem>();
            for (int i = 0; i < _list.Items.Count; i++)
            {
                if (_list.Items[i].Checked)
                {
                    checkedRows.Add(_list.Items[i]);
                }
            }

            if (checkedRows.Count == 0)
            {
                MessageBox.Show(this, "请先勾选要清理的失效项。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (MessageBox.Show(
                    this,
                    string.Format("确定永久删除选中的 {0} 个失效启动项吗？", checkedRows.Count),
                    "确认清理",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            int ok = 0;
            int fail = 0;
            string lastErr = string.Empty;
            for (int i = checkedRows.Count - 1; i >= 0; i--)
            {
                StartupItem item = checkedRows[i].Tag as StartupItem;
                StartupActionResult res = StartupEngine.DeleteItem(item);
                if (res.Success)
                {
                    ok++;
                    DeletedCount++;
                    DeletedItems.Add(item);
                    _list.Items.Remove(checkedRows[i]);
                }
                else
                {
                    fail++;
                    lastErr = res.ErrorMessage;
                    if (res.RequiresElevation)
                    {
                        NeedElevation = true;
                    }
                }
            }

            if (fail == 0)
            {
                MessageBox.Show(this, string.Format("已清理 {0} 个失效启动项。", ok), "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                MessageBox.Show(
                    this,
                    string.Format("成功清理 {0} 个，失败 {1} 个。\n原因: {2}", ok, fail, lastErr),
                    "部分完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        }
    }

    internal sealed class HistoryDialog : Form
    {
        public bool Cleared { get; private set; }

        public HistoryDialog(List<OperationHistoryItem> history)
        {
            Text = "启动项变更操作记录";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 410);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            ListView list = new ListView();
            list.Location = new Point(14, 14);
            list.Size = new Size(732, 340);
            list.View = View.Details;
            list.FullRowSelect = true;
            list.GridLines = true;
            list.Columns.Add("时间", 142);
            list.Columns.Add("操作", 76);
            list.Columns.Add("启动项名称", 180);
            list.Columns.Add("来源", 136);
            list.Columns.Add("详情", 180);

            if (history != null)
            {
                for (int i = history.Count - 1; i >= 0; i--)
                {
                    OperationHistoryItem h = history[i];
                    ListViewItem lvi = new ListViewItem(h.TimeText);
                    lvi.SubItems.Add(h.Action);
                    lvi.SubItems.Add(h.ItemName);
                    lvi.SubItems.Add(h.SourceLabel);
                    lvi.SubItems.Add(h.Detail);
                    list.Items.Add(lvi);
                }
            }

            Button btnClear = new Button();
            btnClear.Text = "清空记录";
            btnClear.Location = new Point(14, 366);
            btnClear.Size = new Size(92, 28);
            btnClear.Click += delegate
            {
                list.Items.Clear();
                Cleared = true;
            };

            Button btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Location = new Point(662, 366);
            btnClose.Size = new Size(84, 28);
            btnClose.DialogResult = DialogResult.OK;

            Controls.Add(list);
            Controls.Add(btnClear);
            Controls.Add(btnClose);
            AcceptButton = btnClose;
            CancelButton = btnClose;
        }
    }
}
