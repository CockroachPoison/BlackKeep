using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BlackKeep.Services;

namespace BlackKeep.Models
{
    public sealed class DisplayInfo : INotifyPropertyChanged
    {
        private bool _isSelected;

        public int Index { get; set; }
        public string DeviceName { get; set; } = string.Empty;
        public string FriendlyName { get; set; } = string.Empty;
        public IntPtr MonitorHandle { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool IsPrimary { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public string TitleText => LocalizationService.Format("DisplayTitle", Index);

        public string PrimaryTag => IsPrimary ? LocalizationService.T("Primary") : LocalizationService.T("Secondary");

        public string ResolutionText => $"{Width} × {Height}";

        public string SubtitleText
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(FriendlyName)
                    && !string.Equals(FriendlyName, TitleText, StringComparison.OrdinalIgnoreCase))
                {
                    return $"{FriendlyName} · {ResolutionText}";
                }
                return $"{PrimaryTag} · {ResolutionText}";
            }
        }

        // 切换语言后通知界面刷新标题文字
        public void NotifyLanguageChanged()
        {
            OnPropertyChanged(nameof(TitleText));
            OnPropertyChanged(nameof(PrimaryTag));
            OnPropertyChanged(nameof(SubtitleText));
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
