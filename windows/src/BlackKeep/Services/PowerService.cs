using System;
using System.Diagnostics;
using BlackKeep.Native;

namespace BlackKeep.Services
{
    public sealed class PowerService : IDisposable
    {
        private readonly object _sync = new object();
        private IntPtr _powerRequestHandle = IntPtr.Zero;
        private bool _displayRequested;
        private bool _systemRequested;
        private bool _executionRequested;

        public uint AcquireActiveKeepAwake(bool keepDisplayActive)
        {
            // 保持后台软件继续跑，适配 Win11 现代待机
            lock (_sync)
            {
                ReleasePowerRequestInternal();

                try
                {
                    var context = new NativeMethods.REASON_CONTEXT
                    {
                        Version = NativeMethods.POWER_REQUEST_CONTEXT_VERSION,
                        Flags = NativeMethods.POWER_REQUEST_CONTEXT_SIMPLE_STRING,
                        SimpleReasonString = "BlackKeep keeping system and applications active"
                    };

                    IntPtr handle = NativeMethods.PowerCreateRequest(ref context);
                    if (handle != IntPtr.Zero && handle != new IntPtr(-1))
                    {
                        _powerRequestHandle = handle;
                        _systemRequested = NativeMethods.PowerSetRequest(handle, NativeMethods.POWER_REQUEST_TYPE.PowerRequestSystemRequired);
                        _executionRequested = NativeMethods.PowerSetRequest(handle, NativeMethods.POWER_REQUEST_TYPE.PowerRequestExecutionRequired);
                        if (keepDisplayActive)
                        {
                            _displayRequested = NativeMethods.PowerSetRequest(handle, NativeMethods.POWER_REQUEST_TYPE.PowerRequestDisplayRequired);
                        }
                    }
                }
                catch
                {
                    // 出错时退回下面的旧版接口
                }

                uint flags = NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED;
                if (keepDisplayActive)
                {
                    flags |= NativeMethods.ES_DISPLAY_REQUIRED;
                }
                return NativeMethods.SetThreadExecutionState(flags);
            }
        }

        public uint ReleaseAwake()
        {
            // 保持后台软件继续跑，适配 Win11 现代待机
            lock (_sync)
            {
                ReleasePowerRequestInternal();
                return NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
            }
        }

        public void ExecuteSleep()
        {
            ReleaseAwake();
            try
            {
                NativeMethods.SetSuspendState(false, false, false);
            }
            catch
            {
                // Ignore if system policy disallows sleep
            }
        }

        public void ExecuteShutdown()
        {
            ReleaseAwake();
            try
            {
                var psi = new ProcessStartInfo("shutdown", "/s /t 5")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi);
            }
            catch
            {
                // Ignore if shutdown cannot be invoked
            }
        }

        private void ReleasePowerRequestInternal()
        {
            if (_powerRequestHandle != IntPtr.Zero)
            {
                try
                {
                    if (_displayRequested)
                    {
                        NativeMethods.PowerClearRequest(_powerRequestHandle, NativeMethods.POWER_REQUEST_TYPE.PowerRequestDisplayRequired);
                    }
                    if (_executionRequested)
                    {
                        NativeMethods.PowerClearRequest(_powerRequestHandle, NativeMethods.POWER_REQUEST_TYPE.PowerRequestExecutionRequired);
                    }
                    if (_systemRequested)
                    {
                        NativeMethods.PowerClearRequest(_powerRequestHandle, NativeMethods.POWER_REQUEST_TYPE.PowerRequestSystemRequired);
                    }
                }
                catch
                {
                }

                try
                {
                    NativeMethods.CloseHandle(_powerRequestHandle);
                }
                catch
                {
                }

                _powerRequestHandle = IntPtr.Zero;
            }

            _displayRequested = false;
            _systemRequested = false;
            _executionRequested = false;
        }

        public void Dispose()
        {
            ReleaseAwake();
        }
    }
}
