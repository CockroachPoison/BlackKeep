namespace BlackKeep.Models
{
    public enum BlackoutMode
    {
        VirtualDisplayOff = 0,
        Overlay = 1
    }

    public enum UnlockMode
    {
        Quick = 0,
        Guard = 1
    }

    public enum TimerAction
    {
        None = 0,
        ExitBlackout = 1,
        Sleep = 2,
        Shutdown = 3
    }

    public enum ActiveSessionState
    {
        Idle = 0,
        VirtualDisplayOffActive = 1,
        OverlayActive = 2
    }

    public enum VddDriverState
    {
        NotInstalled = 0,
        InstalledDisabled = 1,
        InstalledReady = 2
    }

    public sealed class VddDriverStatus
    {
        public VddDriverState State { get; set; }
        public string DeviceName { get; set; } = string.Empty;
        public string InstanceId { get; set; } = string.Empty;

        public bool IsInstalled => State != VddDriverState.NotInstalled;
        public bool IsReady => State == VddDriverState.InstalledReady;

        public string SummaryText
        {
            get
            {
                switch (State)
                {
                    case VddDriverState.InstalledReady:
                        return Services.LocalizationService.T("DriverInstalled");
                    case VddDriverState.InstalledDisabled:
                        return Services.LocalizationService.T("DriverDisabled");
                    default:
                        return Services.LocalizationService.T("DriverNotInstalled");
                }
            }
        }
    }

    public sealed class VddOperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool RebootRequired { get; set; }

        public static VddOperationResult Ok(string message, bool rebootRequired = false)
        {
            return new VddOperationResult
            {
                Success = true,
                Message = message,
                RebootRequired = rebootRequired
            };
        }

        public static VddOperationResult Fail(string message)
        {
            return new VddOperationResult
            {
                Success = false,
                Message = message
            };
        }
    }
}
