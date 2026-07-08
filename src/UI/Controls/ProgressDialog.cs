// ============================================================================
// ProgressDialog.cs
// BOM 分析进度对话框（简化版）
// ============================================================================

using System;
using Eto.Drawing;
using Eto.Forms;
using Rhino;

namespace RhinoBOMPlugin.UI.Controls
{
    /// <summary>
    /// BOM 分析进度对话框。
    /// </summary>
    public class ProgressDialog : Form, IProgress<double>
    {
        private readonly ProgressBar _progressBar;
        private readonly Label _stageLabel;
        private readonly Label _percentLabel;
        private readonly TextArea _logTextArea;
        private readonly Button _cancelButton;

        private bool _isCancelled;
        private readonly object _lockObj = new object();

        public bool IsCancelled
        {
            get { lock (_lockObj) { return _isCancelled; } }
        }

        public string StageName
        {
            get => _stageLabel.Text;
            set => Application.Instance.Invoke(() => _stageLabel.Text = value ?? "");
        }

        public ProgressDialog()
        {
            Title = "BOM 分析进度";
            MinimumSize = new Size(500, 350);
            Size = new Size(520, 380);
            Resizable = false;
            ShowInTaskbar = true;
            Topmost = true;
            Owner = Application.Instance.MainForm;

            _stageLabel = new Label { Text = "准备中..." };
            _percentLabel = new Label { Text = "0%", Width = 60 };

            var topLayout = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Padding = 10,
                Spacing = 10,
                Items = { new StackLayoutItem(_stageLabel, true), _percentLabel }
            };

            _progressBar = new ProgressBar { MinValue = 0, MaxValue = 100, Value = 0 };

            _logTextArea = new TextArea
            {
                ReadOnly = true,
                Height = 200,
                Wrap = false
            };

            _cancelButton = new Button { Text = "取消", Width = 80 };
            _cancelButton.Click += (s, e) => OnCancel();

            var bottomLayout = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Padding = 10,
                Items = { new StackLayoutItem(null, true), _cancelButton }
            };

            Content = new StackLayout
            {
                Padding = 0,
                Spacing = 5,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Items = { topLayout, _progressBar, _logTextArea, bottomLayout }
            };

            Closing += (s, e) =>
            {
                if (!IsCancelled && _progressBar.Value < 100)
                {
                    _isCancelled = true;
                }
            };
        }

        public void Report(double value)
        {
            Application.Instance.Invoke(() =>
            {
                int percent = (int)(value * 100);
                _progressBar.Value = percent;
                _percentLabel.Text = $"{percent}%";
            });
        }

        public void SetStage(string stageName)
        {
            Application.Instance.Invoke(() => _stageLabel.Text = stageName ?? "");
        }

        public void AddLog(string message)
        {
            Application.Instance.Invoke(() =>
            {
                _logTextArea.Text += $"[{DateTime.Now:HH:mm:ss}] {message}\n";
            });
        }

        public void AddLogWithTimestamp(string message) => AddLog(message);

        public void SetCompleted(bool success)
        {
            Application.Instance.Invoke(() =>
            {
                _progressBar.Value = 100;
                _percentLabel.Text = "100%";
                _stageLabel.Text = success ? "分析完成" : "分析失败";
                _cancelButton.Text = "关闭";
            });
        }

        private void OnCancel()
        {
            _isCancelled = true;
            _cancelButton.Enabled = false;
            _cancelButton.Text = "已取消";
            AddLog("用户请求取消...");
            Close();
        }
    }
}
