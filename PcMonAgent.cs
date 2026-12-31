using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace PcMon
{
    public class CustomCleanDirConfig
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Path { get; set; }
        public string Note { get; set; }
        public int OlderThanDays { get; set; }
    }

    public class MonConfig
    {
        public int Port = 18962;
        public bool ShowTrayIcon = true;
        public int SampleIntervalSeconds = 300;
        public int CompileRecheckSeconds = 90;
        public int ToastEscalateMinutes = 10;
        public int CooldownMinutes = 30;
        public int DiskAlertCooldownMinutes = 1440;
        public int AiFingerprintHours = 6;
        public string ToastAppId = "PcMonitor";
        public string BotName = "";
        public string OrcaCliPath = "";
        public string WebhookUrl = "";
        public ThresholdConfig Thresholds = new ThresholdConfig();
        public List<string> ProtectedProcesses = new List<string>();
        public List<string> CompilerProcesses = new List<string>();
        public List<string> BrowsersAndEditors = new List<string>();
        public List<string> SafeTempSubfolders = new List<string>();
        public List<CustomCleanDirConfig> CustomCleanDirs = new List<CustomCleanDirConfig>();
    }

    public class ThresholdConfig
    {
        public double CommitWarnPct = 82.0;
        public double CommitRecoverPct = 76.0;
        public double CommitCriticalPct = 91.0;
        public double CommitSpikeGb = 6.0;
        public double CommitSpikePct = 10.0;
        public double PhysRamLowPrioPct = 80.0;
        public double PhysRamWarnPct = 90.0;
        public double PhysRamCriticalPct = 95.0;
        public double CpuBgProcEcoPct = 12.0;
        public double CpuTotalWarnPct = 88.0;
        public double CpuTotalCriticalPct = 95.0;
        public double VramWarnPct = 88.0;
        public double VramCriticalPct = 95.0;
        public double CDriveWarnGb = 35.0;
        public double CDriveCriticalGb = 12.0;
        public double CDriveWarnPct = 10.0;
        public double CDriveCriticalPct = 4.0;
        public int IdleProcessMinutes = 30;
        public int UserAwayIdleMinutes = 5;
    }

    public class ProcSnap
    {
        public int Pid;
        public int ParentPid;
        public string Name;
        public long CreateTime;
        public long CpuTicks;
        public long WorkingSet;
        public long CommitBytes;
        public long IoBytes;
        public double CpuPct;
        public double IdleMinutes;
        public string Worktree;
    }

    public class PrevProcState
    {
        public long CreateTime;
        public long CpuTicks;
        public long IoBytes;
        public DateTime LastActiveUtc;
        public int HighCpuStreak;
    }

    public class ThrottleEntry
    {
        public int Pid { get; set; }
        public long CreateTime { get; set; }
        public string Name { get; set; }
        public bool EcoQoS { get; set; }
        public bool LowMem { get; set; }
        public string AppliedAt { get; set; }
    }

    public class AlertOption
    {
        public string Code { get; set; }
        public string ShortLabel { get; set; }
        public string Description { get; set; }
        public string ActionType { get; set; }
        public int TargetPid { get; set; }
        public long TargetCreateTime { get; set; }
        public string TargetName { get; set; }
        public double ExpectedFreeGb { get; set; }
    }

    public class AlertRecord
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Severity { get; set; }
        public string Status { get; set; } // pending, resolved, ignored, superseded
        public string Title { get; set; }
        public string Line1 { get; set; }
        public string Line2 { get; set; }
        public string Line3 { get; set; }
        public double TriggerMetricPct { get; set; }
        public double TriggerCommitGb { get; set; }
        public string CreatedAt { get; set; }
        public long CreatedUnix { get; set; }
        public bool ToastSent { get; set; }
        public bool FeishuSent { get; set; }
        public string ToastTag { get; set; }
        public string ResolutionNote { get; set; }
        public List<AlertOption> Options { get; set; }
    }

    public class TicketRecord
    {
        public string Ticket { get; set; }
        public string AlertId { get; set; }
        public string OptionCode { get; set; }
        public long ExpiresUnix { get; set; }
    }

    public class CooldownEntry
    {
        public string Category { get; set; }
        public string Severity { get; set; }
        public double LastCommitGb { get; set; }
        public long UntilUnix { get; set; }
    }

    public class DiskCleanItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string PathHint { get; set; }
        public double SizeGb { get; set; }
        public int Count { get; set; }
        public bool Recommended { get; set; }
        public string Tag { get; set; }
        public string Note { get; set; }
    }

    public class DiskScanReport
    {
        public string ScannedAt { get; set; }
        public double CDriveFreeGb { get; set; }
        public double CDriveTotalGb { get; set; }
        public double TotalReclaimGb { get; set; }
        public double RecommendedGb { get; set; }
        public List<DiskCleanItem> Items { get; set; }
        public List<string> ProtectedNotes { get; set; }
    }

    public class DiskCleanJobState
    {
        private int _deletedFiles;
        private int _skippedCount;
        private long _deletedBytes;

        public string JobId = "";
        public bool Running;
        public string Phase = "idle"; // idle, deleting, rescanning, done, error
        public string CurrentItem = "";
        public List<string> SelectedIds = new List<string>();
        public DateTime StartedUtc = DateTime.MinValue;
        public DateTime? FinishedUtc;
        public double FreedGb;
        public double DeletedGb;
        public double CFreeGb;
        public string Error = "";
        public DiskScanReport Disk;

        public int DeletedFiles
        {
            get { return Interlocked.Add(ref _deletedFiles, 0); }
        }

        public int SkippedCount
        {
            get { return Interlocked.Add(ref _skippedCount, 0); }
        }

        public long DeletedBytes
        {
            get { return Interlocked.Read(ref _deletedBytes); }
        }

        public double ElapsedSec
        {
            get
            {
                if (StartedUtc == DateTime.MinValue) return 0.0;
                DateTime endUtc = Running ? DateTime.UtcNow : (FinishedUtc ?? DateTime.UtcNow);
                return Math.Round(Math.Max(0.0, (endUtc - StartedUtc).TotalSeconds), 1);
            }
        }

        public void RecordDeleted(int files, long bytes)
        {
            if (files != 0) Interlocked.Add(ref _deletedFiles, files);
            if (bytes != 0) Interlocked.Add(ref _deletedBytes, bytes);
        }

        public void RecordSkipped(int count)
        {
            if (count != 0) Interlocked.Add(ref _skippedCount, count);
        }
    }

    public class PowerPlanInfo
    {
        public string guid { get; set; }
        public string name { get; set; }
        public bool active { get; set; }
    }

    public class TuneBaseline
    {
        public string SavedAt { get; set; }
        public string PowerPlanGuid { get; set; }
        public bool EnableTransparency { get; set; }
        public bool MinAnimate { get; set; }
        public bool TaskbarAnimations { get; set; }
        public bool DropShadow { get; set; }
        public bool MenuFade { get; set; }
        public bool SelectionFade { get; set; }
        public bool TooltipAnimation { get; set; }
        public bool ComboBoxAnimation { get; set; }
        public bool ListBoxSmoothScrolling { get; set; }
        public bool AutoGameModeEnabled { get; set; }
        public int? PcieAspmAcIndex { get; set; }
        public string PcieAspmPlanGuid { get; set; }
        public string SecondaryAspmPlanGuid { get; set; }
        public int? SecondaryAspmAcIndex { get; set; }
        public bool? HasDirectXGlobalSettings { get; set; }
        public string DirectXUserGlobalSettings { get; set; }
        public bool? HasSwapEffectUpgradeKey { get; set; }
        public string SwapEffectUpgradeValue { get; set; }
    }

    internal enum TrayHealthState
    {
        Normal = 0,
        Muted = 1,
        Warn = 2,
        Critical = 3
    }

    internal struct VramCandidate
    {
        public int Pid;
        public ulong Bytes;
        public string Source;
    }

    internal struct C1Target
    {
        public DirectoryInfo Dir;
        public bool IsVsUnpack;
    }

    internal enum RegReadStatus
    {
        Present = 0,
        Missing = 1,
        Error = 2
    }

    internal enum VramProcRole
    {
        ReclaimableGpuSubprocess = 0,
        ProtectedSystemOrRemote = 1,
        ProtectedHostOrForeground = 2,
        ProtectedShellOrAgent = 3,
        StandaloneWorkload = 4
    }

    internal sealed class VramProcItem
    {
        public int pid { get; set; }
        public string createTime { get; set; }
        public string name { get; set; }
        public string displayName { get; set; }
        public double vramMb { get; set; }
        public string role { get; set; }
        public string roleLabel { get; set; }
        public bool reclaimable { get; set; }
        public string source { get; set; }
    }

    internal struct VramReclaimTarget
    {
        public int pid;
        public long createTime;
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal;
            public UIntPtr CommitLimit;
            public UIntPtr CommitPeak;
            public UIntPtr PhysicalTotal;
            public UIntPtr PhysicalAvailable;
            public UIntPtr SystemCache;
            public UIntPtr KernelTotal;
            public UIntPtr KernelPaged;
            public UIntPtr KernelNonpaged;
            public UIntPtr PageSize;
            public uint HandleCount;
            public uint ProcessCount;
            public uint ThreadCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_POWER_THROTTLING_STATE
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORY_PRIORITY_INFORMATION
        {
            public uint MemoryPriority;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DXGI_QUERY_VIDEO_MEMORY_INFO
        {
            public ulong Budget;
            public ulong CurrentUsage;
            public ulong AvailableForReservation;
            public ulong CurrentReservation;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(out long lpIdleTime, out long lpKernelTime, out long lpUserTime);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool GetDiskFreeSpaceExW(string lpDirectoryName, out ulong lpFreeBytesAvailable, out ulong lpTotalNumberOfBytes, out ulong lpTotalNumberOfFreeBytes);

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength, out int ReturnLength);

        [DllImport("user32.dll")]
        public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [StructLayout(LayoutKind.Sequential)]
        public struct ANIMATIONINFO
        {
            public uint cbSize;
            public int iMinAnimate;
        }

        public const uint SPI_GETANIMATION = 0x0048;
        public const uint SPI_SETANIMATION = 0x0049;
        public const uint SPI_GETCOMBOBOXANIMATION = 0x1004;
        public const uint SPI_SETCOMBOBOXANIMATION = 0x1005;
        public const uint SPI_GETLISTBOXSMOOTHSCROLLING = 0x1006;
        public const uint SPI_SETLISTBOXSMOOTHSCROLLING = 0x1007;
        public const uint SPI_GETMENUFADE = 0x1012;
        public const uint SPI_SETMENUFADE = 0x1013;
        public const uint SPI_GETSELECTIONFADE = 0x1014;
        public const uint SPI_SETSELECTIONFADE = 0x1015;
        public const uint SPI_GETTOOLTIPANIMATION = 0x1016;
        public const uint SPI_SETTOOLTIPANIMATION = 0x1017;
        public const uint SPI_GETDROPSHADOW = 0x1024;
        public const uint SPI_SETDROPSHADOW = 0x1025;
        public const uint SPIF_UPDATEINIFILE = 0x0001;
        public const uint SPIF_SENDCHANGE = 0x0002;
        public const uint WM_SETTINGCHANGE = 0x001A;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, ref ANIMATIONINFO pvParam, uint fWinIni);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBinW(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBinW(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessInformation(IntPtr hProcess, int ProcessInformationClass, IntPtr ProcessInformation, uint ProcessInformationSize);

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLinkCoClass { }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out ushort pwHotkey);
            void SetHotkey(ushort wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptrVal;
            [FieldOffset(16)] public ulong padding;
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        private interface IPropertyStore
        {
            void GetCount(out uint cProps);
            void GetAt(uint iProp, out PROPERTYKEY pkey);
            void GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            void SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            void Commit();
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        public static bool CreateShortcutWithAumid(string lnkPath, string targetExe, string workingDir, string description, string appUserModelId)
        {
            object shellLinkObj = null;
            try
            {
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                shellLinkObj = new ShellLinkCoClass();
                IShellLinkW link = (IShellLinkW)shellLinkObj;
                link.SetPath(targetExe);
                link.SetWorkingDirectory(workingDir);
                link.SetDescription(description);
                link.SetIconLocation(targetExe, 0);

                IPropertyStore propStore = (IPropertyStore)shellLinkObj;
                PROPERTYKEY aumidKey = new PROPERTYKEY
                {
                    fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
                    pid = 5
                };
                PROPVARIANT pv = new PROPVARIANT
                {
                    vt = 31, // VT_LPWSTR
                    ptrVal = Marshal.StringToCoTaskMemUni(appUserModelId)
                };
                try
                {
                    propStore.SetValue(ref aumidKey, ref pv);
                    propStore.Commit();
                }
                finally
                {
                    PropVariantClear(ref pv);
                }

                IPersistFile persistFile = (IPersistFile)shellLinkObj;
                persistFile.Save(lnkPath, true);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (shellLinkObj != null)
                {
                    try { Marshal.ReleaseComObject(shellLinkObj); } catch { }
                }
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformationEx(int RelationshipType, IntPtr Buffer, ref uint ReturnedLength);

        private const int RelationProcessorCore = 0;

        public static bool DetectHybridCpuCores()
        {
            uint len = 0;
            GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref len);
            if (len == 0) return false;
            IntPtr buf = Marshal.AllocHGlobal((int)len);
            try
            {
                if (!GetLogicalProcessorInformationEx(RelationProcessorCore, buf, ref len))
                    return false;
                HashSet<byte> classes = new HashSet<byte>();
                int offset = 0;
                while (offset + 10 <= (int)len)
                {
                    IntPtr cur = IntPtr.Add(buf, offset);
                    int rel = Marshal.ReadInt32(cur, 0);
                    int size = Marshal.ReadInt32(cur, 4);
                    if (size <= 0 || offset + size > (int)len) break;
                    if (rel == RelationProcessorCore)
                        classes.Add(Marshal.ReadByte(cur, 9));
                    offset += size;
                }
                return classes.Count > 1;
            }
            catch
            {
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetProcessTimes(IntPtr hProcess, out long lpCreationTime, out long lpExitTime, out long lpKernelTime, out long lpUserTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct OSVERSIONINFOEXW
        {
            public uint dwOSVersionInfoSize;
            public uint dwMajorVersion;
            public uint dwMinorVersion;
            public uint dwBuildNumber;
            public uint dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll")]
        public static extern int RtlGetVersion(ref OSVERSIONINFOEXW lpVersionInformation);

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3DKMT_ADAPTERINFO
        {
            public uint hAdapter;
            public LUID AdapterLuid;
            public uint NumOfSources;
            public int bPresentMoveRegionsPreferred;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3DKMT_ENUMADAPTERS2
        {
            public uint NumAdapters;
            public IntPtr pAdapters;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3DKMT_QUERYADAPTERINFO
        {
            public uint hAdapter;
            public uint Type;
            public IntPtr pPrivateDriverData;
            public uint PrivateDriverDataSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3DKMT_CLOSEADAPTER
        {
            public uint hAdapter;
        }

        [DllImport("gdi32.dll")]
        private static extern int D3DKMTEnumAdapters2(ref D3DKMT_ENUMADAPTERS2 param);

        [DllImport("gdi32.dll")]
        private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO param);

        [DllImport("gdi32.dll")]
        private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER param);

        private const uint KmtQaiTypeWddm27Caps = 70;
        private const int NvmlErrorInsufficientSize = 7;

        public static bool TryQueryHagsCaps(out bool supported, out bool enabled)
        {
            supported = false;
            enabled = false;
            IntPtr buf = IntPtr.Zero;
            IntPtr capsPtr = IntPtr.Zero;
            uint[] openedHandles = null;
            int openedCount = 0;
            try
            {
                D3DKMT_ENUMADAPTERS2 en = new D3DKMT_ENUMADAPTERS2();
                if (D3DKMTEnumAdapters2(ref en) != 0 || en.NumAdapters == 0)
                    return false;

                uint allocCount = Math.Min(en.NumAdapters, 64u);
                int itemSize = Marshal.SizeOf(typeof(D3DKMT_ADAPTERINFO));
                buf = Marshal.AllocHGlobal(itemSize * (int)allocCount);
                capsPtr = Marshal.AllocHGlobal(4);

                en.NumAdapters = allocCount;
                en.pAdapters = buf;
                if (D3DKMTEnumAdapters2(ref en) != 0)
                    return false;

                uint count = Math.Min(allocCount, en.NumAdapters);
                openedHandles = new uint[count];
                for (uint i = 0; i < count; i++)
                {
                    D3DKMT_ADAPTERINFO info = (D3DKMT_ADAPTERINFO)Marshal.PtrToStructure(
                        IntPtr.Add(buf, (int)i * itemSize), typeof(D3DKMT_ADAPTERINFO));
                    if (info.hAdapter != 0)
                        openedHandles[openedCount++] = info.hAdapter;
                }

                bool queriedAny = false;
                for (int i = 0; i < openedCount; i++)
                {
                    Marshal.WriteInt32(capsPtr, 0);
                    D3DKMT_QUERYADAPTERINFO q = new D3DKMT_QUERYADAPTERINFO
                    {
                        hAdapter = openedHandles[i],
                        Type = KmtQaiTypeWddm27Caps,
                        pPrivateDriverData = capsPtr,
                        PrivateDriverDataSize = 4
                    };
                    if (D3DKMTQueryAdapterInfo(ref q) == 0)
                    {
                        queriedAny = true;
                        uint caps = (uint)Marshal.ReadInt32(capsPtr);
                        if ((caps & 1u) != 0) supported = true;
                        if ((caps & 2u) != 0) enabled = true;
                    }
                }
                return queriedAny;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (openedHandles != null)
                {
                    for (int i = 0; i < openedCount; i++)
                    {
                        if (openedHandles[i] == 0) continue;
                        try
                        {
                            D3DKMT_CLOSEADAPTER cl = new D3DKMT_CLOSEADAPTER { hAdapter = openedHandles[i] };
                            D3DKMTCloseAdapter(ref cl);
                        }
                        catch { }
                    }
                }
                if (capsPtr != IntPtr.Zero) Marshal.FreeHGlobal(capsPtr);
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            }
        }

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpLibFileName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hLibModule);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [StructLayout(LayoutKind.Sequential)]
        public struct NvmlMemory
        {
            public ulong Total;
            public ulong Free;
            public ulong Used;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlInitDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlShutdownDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetHandleDelegate(uint index, out IntPtr device);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetMemDelegate(IntPtr device, out NvmlMemory memory);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetNameDelegate(IntPtr device, byte[] name, uint length);

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlProcessInfoV2
        {
            public uint Pid;
            public ulong UsedGpuMemory;
            public uint GpuInstanceId;
            public uint ComputeInstanceId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlProcessInfoV1
        {
            public uint Pid;
            public ulong UsedGpuMemory;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetRunningProcsDelegate(IntPtr device, ref uint infoCount, IntPtr infos);

        private static void QueryNvmlProcList(IntPtr hLib, IntPtr dev, string[] candidateSymbols, Dictionary<int, ulong> acc)
        {
            IntPtr fnPtr = IntPtr.Zero;
            bool isV1 = false;
            foreach (string sym in candidateSymbols)
            {
                fnPtr = GetProcAddress(hLib, sym);
                if (fnPtr != IntPtr.Zero)
                {
                    isV1 = !sym.EndsWith("_v2", StringComparison.Ordinal) && !sym.EndsWith("_v3", StringComparison.Ordinal);
                    break;
                }
            }
            if (fnPtr == IntPtr.Zero) return;

            NvmlGetRunningProcsDelegate fn = (NvmlGetRunningProcsDelegate)Marshal.GetDelegateForFunctionPointer(
                fnPtr, typeof(NvmlGetRunningProcsDelegate));
            int elemSize = isV1 ? Marshal.SizeOf(typeof(NvmlProcessInfoV1)) : Marshal.SizeOf(typeof(NvmlProcessInfoV2));
            uint count = 64;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                IntPtr buf = Marshal.AllocHGlobal(elemSize * (int)count);
                try
                {
                    uint requested = count;
                    int rc = fn(dev, ref requested, buf);
                    if (rc == NvmlErrorInsufficientSize && attempt == 0)
                    {
                        count = Math.Min(Math.Max(requested + 16u, count * 2u), 1024u);
                        continue;
                    }
                    if (rc != 0) return;

                    uint returned = Math.Min(requested, count);
                    for (uint i = 0; i < returned; i++)
                    {
                        IntPtr itemPtr = IntPtr.Add(buf, (int)i * elemSize);
                        uint pid;
                        ulong usedBytes;
                        if (isV1)
                        {
                            NvmlProcessInfoV1 item = (NvmlProcessInfoV1)Marshal.PtrToStructure(itemPtr, typeof(NvmlProcessInfoV1));
                            pid = item.Pid;
                            usedBytes = item.UsedGpuMemory;
                        }
                        else
                        {
                            NvmlProcessInfoV2 item = (NvmlProcessInfoV2)Marshal.PtrToStructure(itemPtr, typeof(NvmlProcessInfoV2));
                            pid = item.Pid;
                            usedBytes = item.UsedGpuMemory;
                        }
                        // NVML returns ulong.MaxValue (NVML_VALUE_NOT_AVAILABLE) under WDDM
                        if (usedBytes == ulong.MaxValue) usedBytes = 0;
                        int pidInt = (int)pid;
                        if (pidInt <= 4) continue;
                        ulong prev;
                        if (!acc.TryGetValue(pidInt, out prev) || usedBytes > prev)
                            acc[pidInt] = usedBytes;
                    }
                    return;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
        }

        public static Dictionary<int, ulong> TryQueryNvmlProcessVram()
        {
            Dictionary<int, ulong> map = new Dictionary<int, ulong>();
            IntPtr hLib = LoadLibraryW("nvml.dll");
            if (hLib == IntPtr.Zero) return map;
            bool inited = false;
            NvmlShutdownDelegate fnShutdown = null;
            try
            {
                IntPtr pInit = GetProcAddress(hLib, "nvmlInit_v2");
                IntPtr pShut = GetProcAddress(hLib, "nvmlShutdown");
                IntPtr pHand = GetProcAddress(hLib, "nvmlDeviceGetHandleByIndex_v2");
                if (pInit == IntPtr.Zero || pShut == IntPtr.Zero || pHand == IntPtr.Zero)
                    return map;

                NvmlInitDelegate fnInit = (NvmlInitDelegate)Marshal.GetDelegateForFunctionPointer(pInit, typeof(NvmlInitDelegate));
                fnShutdown = (NvmlShutdownDelegate)Marshal.GetDelegateForFunctionPointer(pShut, typeof(NvmlShutdownDelegate));
                NvmlGetHandleDelegate fnHand = (NvmlGetHandleDelegate)Marshal.GetDelegateForFunctionPointer(pHand, typeof(NvmlGetHandleDelegate));

                if (fnInit() != 0) return map;
                inited = true;

                IntPtr dev;
                if (fnHand(0, out dev) != 0 || dev == IntPtr.Zero) return map;

                QueryNvmlProcList(hLib, dev, new[]
                {
                    "nvmlDeviceGetGraphicsRunningProcesses_v3",
                    "nvmlDeviceGetGraphicsRunningProcesses_v2",
                    "nvmlDeviceGetGraphicsRunningProcesses"
                }, map);
                QueryNvmlProcList(hLib, dev, new[]
                {
                    "nvmlDeviceGetComputeRunningProcesses_v3",
                    "nvmlDeviceGetComputeRunningProcesses_v2",
                    "nvmlDeviceGetComputeRunningProcesses"
                }, map);
            }
            catch
            {
                return map;
            }
            finally
            {
                if (inited && fnShutdown != null)
                {
                    try { fnShutdown(); } catch { }
                }
                FreeLibrary(hLib);
            }
            return map;
        }

        public static bool TryQueryNvmlVram(out double usedGb, out double totalGb, bool queryName, out string gpuName)
        {
            usedGb = 0;
            totalGb = 0;
            gpuName = "";
            IntPtr hLib = LoadLibraryW("nvml.dll");
            if (hLib == IntPtr.Zero) return false;
            bool inited = false;
            NvmlShutdownDelegate fnShutdown = null;
            try
            {
                IntPtr pInit = GetProcAddress(hLib, "nvmlInit_v2");
                IntPtr pShut = GetProcAddress(hLib, "nvmlShutdown");
                IntPtr pHand = GetProcAddress(hLib, "nvmlDeviceGetHandleByIndex_v2");
                IntPtr pMem  = GetProcAddress(hLib, "nvmlDeviceGetMemoryInfo");
                if (pInit == IntPtr.Zero || pShut == IntPtr.Zero || pHand == IntPtr.Zero || pMem == IntPtr.Zero)
                    return false;

                NvmlInitDelegate fnInit = (NvmlInitDelegate)Marshal.GetDelegateForFunctionPointer(pInit, typeof(NvmlInitDelegate));
                fnShutdown = (NvmlShutdownDelegate)Marshal.GetDelegateForFunctionPointer(pShut, typeof(NvmlShutdownDelegate));
                NvmlGetHandleDelegate fnHand = (NvmlGetHandleDelegate)Marshal.GetDelegateForFunctionPointer(pHand, typeof(NvmlGetHandleDelegate));
                NvmlGetMemDelegate fnMem = (NvmlGetMemDelegate)Marshal.GetDelegateForFunctionPointer(pMem, typeof(NvmlGetMemDelegate));

                if (fnInit() != 0) return false;
                inited = true;

                IntPtr dev;
                if (fnHand(0, out dev) != 0 || dev == IntPtr.Zero) return false;

                if (queryName)
                {
                    IntPtr pName = GetProcAddress(hLib, "nvmlDeviceGetName");
                    if (pName != IntPtr.Zero)
                    {
                        NvmlGetNameDelegate fnName = (NvmlGetNameDelegate)Marshal.GetDelegateForFunctionPointer(pName, typeof(NvmlGetNameDelegate));
                        byte[] nameBuf = new byte[96];
                        if (fnName(dev, nameBuf, (uint)nameBuf.Length) == 0)
                        {
                            int nul = Array.IndexOf(nameBuf, (byte)0);
                            int len = nul >= 0 ? nul : nameBuf.Length;
                            gpuName = Encoding.UTF8.GetString(nameBuf, 0, len).Trim();
                        }
                    }
                }

                NvmlMemory mem;
                if (fnMem(dev, out mem) == 0 && mem.Total > 0)
                {
                    totalGb = Math.Round(mem.Total / 1073741824.0, 2);
                    usedGb = Math.Round(mem.Used / 1073741824.0, 2);
                    return true;
                }
            }
            catch
            {
                return false;
            }
            finally
            {
                if (inited && fnShutdown != null)
                {
                    try { fnShutdown(); } catch { }
                }
                FreeLibrary(hLib);
            }
            return false;
        }

        public static void TrimOwnMemory()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }

        [DllImport("dxgi.dll")]
        public static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Delegate(IntPtr thisPtr, uint adapterIndex, out IntPtr ppAdapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Delegate(IntPtr thisPtr, IntPtr pDesc);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int QueryVideoMemoryInfoDelegate(IntPtr thisPtr, uint nodeIndex, int memorySegmentGroup, out DXGI_QUERY_VIDEO_MEMORY_INFO pVideoMemoryInfo);

        public static bool TryQueryGpuVram(out double usedGb, out double totalGb, out string gpuName)
        {
            usedGb = 0;
            totalGb = 0;
            gpuName = "";
            IntPtr factory = IntPtr.Zero;
            IntPtr descBuf = Marshal.AllocHGlobal(512);
            try
            {
                Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                Guid iidAdapter3 = new Guid("645967A4-1392-4310-A798-8053CE3E93FD");
                if (CreateDXGIFactory1(ref iidFactory1, out factory) < 0 || factory == IntPtr.Zero)
                    return false;

                IntPtr factoryVtbl = Marshal.ReadIntPtr(factory);
                // IDXGIFactory1::EnumAdapters1 is slot 12
                IntPtr enumPtr = Marshal.ReadIntPtr(factoryVtbl, 12 * IntPtr.Size);
                EnumAdapters1Delegate enumAdapters1 = (EnumAdapters1Delegate)Marshal.GetDelegateForFunctionPointer(enumPtr, typeof(EnumAdapters1Delegate));

                ulong bestDedicated = 0;
                for (uint i = 0; i < 8; i++)
                {
                    IntPtr adapter = IntPtr.Zero;
                    if (enumAdapters1(factory, i, out adapter) < 0 || adapter == IntPtr.Zero)
                        break;
                    try
                    {
                        for (int z = 0; z < 512; z += 8) Marshal.WriteInt64(descBuf, z, 0L);
                        IntPtr adapterVtbl = Marshal.ReadIntPtr(adapter);
                        // IDXGIAdapter1::GetDesc1 is slot 10
                        IntPtr getDescPtr = Marshal.ReadIntPtr(adapterVtbl, 10 * IntPtr.Size);
                        GetDesc1Delegate getDesc1 = (GetDesc1Delegate)Marshal.GetDelegateForFunctionPointer(getDescPtr, typeof(GetDesc1Delegate));
                        if (getDesc1(adapter, descBuf) >= 0)
                        {
                            // DXGI_ADAPTER_DESC1 x64 offsets: 0x00=WCHAR[128], 0x110=DedicatedVideoMemory (8B), 0x130=Flags (4B)
                            string descName = Marshal.PtrToStringUni(descBuf) ?? "GPU";
                            ulong ded = (ulong)Marshal.ReadInt64(descBuf, 0x110);
                            uint flags = (uint)Marshal.ReadInt32(descBuf, 0x130);

                            // Skip software flag (2) and tiny virtual display adapters
                            if ((flags & 2u) == 0 && ded > bestDedicated && ded > (256UL * 1024 * 1024))
                            {
                                IntPtr adapter3 = IntPtr.Zero;
                                if (Marshal.QueryInterface(adapter, ref iidAdapter3, out adapter3) >= 0 && adapter3 != IntPtr.Zero)
                                {
                                    try
                                    {
                                        IntPtr a3Vtbl = Marshal.ReadIntPtr(adapter3);
                                        // IDXGIAdapter3::QueryVideoMemoryInfo is slot 14
                                        IntPtr qPtr = Marshal.ReadIntPtr(a3Vtbl, 14 * IntPtr.Size);
                                        QueryVideoMemoryInfoDelegate queryInfo = (QueryVideoMemoryInfoDelegate)Marshal.GetDelegateForFunctionPointer(qPtr, typeof(QueryVideoMemoryInfoDelegate));
                                        DXGI_QUERY_VIDEO_MEMORY_INFO memInfo;
                                        if (queryInfo(adapter3, 0, 0 /* DXGI_MEMORY_SEGMENT_GROUP_LOCAL */, out memInfo) >= 0)
                                        {
                                            bestDedicated = ded;
                                            totalGb = Math.Round(ded / (1024.0 * 1024.0 * 1024.0), 2);
                                            usedGb = Math.Round(memInfo.CurrentUsage / (1024.0 * 1024.0 * 1024.0), 2);
                                            gpuName = descName.Trim();
                                        }
                                    }
                                    finally
                                    {
                                        Marshal.Release(adapter3);
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        Marshal.Release(adapter);
                    }
                }
                return bestDedicated > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(descBuf);
                if (factory != IntPtr.Zero) Marshal.Release(factory);
            }
        }

        public static bool SetEcoQoS(int pid, long expectedCreateTime, bool enable)
        {
            IntPtr hProc = OpenProcess(0x0200 | 0x1000 /* SET_INFORMATION | QUERY_LIMITED_INFORMATION */, false, pid);
            if (hProc == IntPtr.Zero) return false;
            IntPtr buf = IntPtr.Zero;
            try
            {
                PROCESS_POWER_THROTTLING_STATE state = new PROCESS_POWER_THROTTLING_STATE();
                state.Version = 1;
                state.ControlMask = 1; // EXECUTION_SPEED
                state.StateMask = enable ? 1u : 0u;
                int sz = Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE));
                buf = Marshal.AllocHGlobal(sz);
                Marshal.StructureToPtr(state, buf, false);
                return SetProcessInformation(hProc, 4 /* ProcessPowerThrottling */, buf, (uint)sz);
            }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                CloseHandle(hProc);
            }
        }

        public static bool SetLowMemoryPriority(int pid, bool low)
        {
            IntPtr hProc = OpenProcess(0x0200 | 0x1000, false, pid);
            if (hProc == IntPtr.Zero) return false;
            IntPtr buf = IntPtr.Zero;
            try
            {
                MEMORY_PRIORITY_INFORMATION info = new MEMORY_PRIORITY_INFORMATION();
                info.MemoryPriority = low ? 2u : 5u;
                int sz = Marshal.SizeOf(typeof(MEMORY_PRIORITY_INFORMATION));
                buf = Marshal.AllocHGlobal(sz);
                Marshal.StructureToPtr(info, buf, false);
                return SetProcessInformation(hProc, 0 /* ProcessMemoryPriority */, buf, (uint)sz);
            }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                CloseHandle(hProc);
            }
        }
    }

    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenu _menu;
        private readonly MenuItem _muteItem;
        private readonly MenuItem _startupItem;
        private readonly Control _invoker;
        private readonly Icon[] _icons;
        private readonly EventWaitHandle _wakeEvt;
        private readonly Action _onExitRequested;
        private TrayHealthState _activeState = (TrayHealthState)(-1);
        private long _lastClickTick;
        private bool _disposed;

        public TrayApplicationContext(EventWaitHandle wakeEvt, Action onExitRequested)
        {
            _wakeEvt = wakeEvt;
            _onExitRequested = onExitRequested;
            try
            {
                _icons = new[]
                {
                    CreateDotIcon(Color.FromArgb(16, 185, 129), Color.FromArgb(6, 95, 70)),
                    CreateDotIcon(Color.FromArgb(59, 130, 246), Color.FromArgb(30, 64, 175)),
                    CreateDotIcon(Color.FromArgb(245, 158, 11), Color.FromArgb(146, 64, 14)),
                    CreateDotIcon(Color.FromArgb(239, 68, 68), Color.FromArgb(153, 27, 27))
                };

                _invoker = new Control();
                IntPtr _ = _invoker.Handle;

                _muteItem = new MenuItem("专注免打扰 1 小时", (s, e) => ThreadPool.QueueUserWorkItem(__ => Program.ToggleMuteFromTray()));
                _startupItem = new MenuItem("开机自动启动", (s, e) => ThreadPool.QueueUserWorkItem(__ => Program.ToggleStartupTaskFromTray()));

                _menu = new ContextMenu(new[]
                {
                    new MenuItem("打开监控看板", (s, e) => Program.OpenDashboard()),
                    new MenuItem("立即采样刷新", (s, e) => { try { _wakeEvt.Set(); } catch { } }),
                    _muteItem,
                    _startupItem,
                    new MenuItem("-"),
                    new MenuItem("退出守护进程", (s, e) => RequestExit())
                });
                _menu.Popup += (s, e) =>
                {
                    _muteItem.Text = Program.IsMuteCurrentlyActive() ? "解除专注免打扰" : "专注免打扰 1 小时";
                    _startupItem.Checked = Program.QueryStartupTaskEnabled();
                };

                _notifyIcon = new NotifyIcon
                {
                    Icon = _icons[(int)TrayHealthState.Normal],
                    Text = "PcMonitor 正在启动...",
                    ContextMenu = _menu,
                    Visible = true
                };
                _activeState = TrayHealthState.Normal;
                _notifyIcon.MouseClick += (s, e) =>
                {
                    if (e.Button != MouseButtons.Left) return;
                    long now = (long)Native.GetTickCount64();
                    if (now - _lastClickTick < 600) return;
                    _lastClickTick = now;
                    Program.OpenDashboard();
                };
            }
            catch
            {
                DisposeResources();
                throw;
            }
        }

        private static Icon CreateDotIcon(Color fillColor, Color ringColor)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush brush = new SolidBrush(fillColor))
                    g.FillEllipse(brush, 2.5f, 2.5f, 11f, 11f);
                using (Pen pen = new Pen(ringColor, 1.2f))
                    g.DrawEllipse(pen, 2.5f, 2.5f, 11f, 11f);
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                        return (Icon)tmp.Clone();
                }
                finally
                {
                    Native.DestroyIcon(hIcon);
                }
            }
        }

        public void UpdateSummary(TrayHealthState state, string summaryText)
        {
            if (_disposed || _invoker == null || !_invoker.IsHandleCreated) return;
            int idx = (int)state;
            if (idx < 0 || idx >= _icons.Length) idx = 0;
            TrayHealthState safeState = (TrayHealthState)idx;
            string safeText = string.IsNullOrEmpty(summaryText) ? "PcMonitor" : summaryText;
            if (safeText.Length > 63) safeText = safeText.Substring(0, 63);
            try
            {
                _invoker.BeginInvoke((MethodInvoker)(() =>
                {
                    if (_disposed) return;
                    if (_activeState != safeState)
                    {
                        _notifyIcon.Icon = _icons[(int)safeState];
                        _activeState = safeState;
                    }
                    _notifyIcon.Text = safeText;
                }));
            }
            catch { }
        }

        public void RequestExit()
        {
            if (_disposed) return;
            if (_invoker != null && _invoker.IsHandleCreated && _invoker.InvokeRequired)
            {
                try { _invoker.BeginInvoke((MethodInvoker)RequestExit); } catch { }
                return;
            }
            DisposeResources();
            if (_onExitRequested != null) _onExitRequested();
            ExitThread();
        }

        private void DisposeResources()
        {
            if (_disposed) return;
            _disposed = true;
            if (_notifyIcon != null)
            {
                try { _notifyIcon.Visible = false; } catch { }
                try { _notifyIcon.Dispose(); } catch { }
            }
            if (_menu != null) { try { _menu.Dispose(); } catch { } }
            if (_icons != null)
            {
                for (int i = 0; i < _icons.Length; i++)
                {
                    if (_icons[i] != null) { try { _icons[i].Dispose(); } catch { } }
                }
            }
            if (_invoker != null) { try { _invoker.Dispose(); } catch { } }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeResources();
            base.Dispose(disposing);
        }
    }

    public static class Program
    {
        private const string DaemonMutexName = @"Local\PcMonAgentV2";
        private const string DaemonWakeEventName = @"Local\PcMonWakeV2";
        private const int DefaultUiPort = 18962;

        private static readonly IReadOnlyList<string> BuiltInProtectedProcesses = Array.AsReadOnly(new[]
        {
            "system", "idle", "registry", "smss", "csrss", "wininit", "services", "lsass",
            "svchost", "fontdrvhost", "winlogon", "dwm", "explorer", "sihost", "taskhostw",
            "searchhost", "startmenuexperiencehost", "shellexperiencehost", "ctfmon",
            "audiodg", "spoolsv", "msmpeng", "nissrv", "securityhealthservice",
            "orca", "code", "cursor", "windsurf", "devenv", "rider64", "jetbrains.rider.backend",
            "idea64", "pycharm64", "webstorm64", "goland64", "clion64",
            "windowsterminal", "openconsole", "conhost", "cmd", "powershell", "pwsh",
            "feishu", "lark", "wechat", "weixin", "wxwork", "dingtalk", "wemeetapp",
            "gameviewerserver", "sunloginclient", "todesk", "pcmonagent"
        });

        private static readonly IReadOnlyList<string> BuiltInBrowsersAndEditors = Array.AsReadOnly(new[]
        {
            "msedge", "chrome", "firefox", "orca", "code", "cursor", "windsurf",
            "devenv", "rider64", "idea64", "pycharm64", "webstorm64", "goland64", "clion64",
            "feishu", "lark", "wechat", "weixin", "wxwork", "dingtalk", "wemeetapp"
        });

        private static string RootDir;
        private static string DataDir;
        private static string StateDir;
        private static string TicketsDir;
        private static MonConfig Config;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        private static readonly string SystemDriveRoot = ResolveSystemDriveRoot();
        private static readonly string SystemDriveLabel = ResolveSystemDriveLabel(SystemDriveRoot);
        private static readonly bool HasHybridCores = Native.DetectHybridCpuCores();

        private static long PrevSysIdle;
        private static long PrevSysKernel;
        private static long PrevSysUser;
        private static DateTime LastSampleUtc = DateTime.MinValue;
        private static DateTime LastEventLogCheckUtc = DateTime.UtcNow.AddMinutes(-10);
        private static double PrevCommitGb = 0;
        private static readonly Dictionary<int, PrevProcState> ProcHistory = new Dictionary<int, PrevProcState>();
        private static string CachedCpuLabel;
        private static string CachedGpuName;
        private static object LastStatusSnapshot;
        private static volatile int ActiveUiPort = 0;
        private static volatile bool DaemonStopRequested = false;
        private static string SessionWriteToken = "";
        private static TcpListener ActiveListener;
        private static TrayApplicationContext ActiveTray;

        private static string ResolveSystemDriveRoot()
        {
            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory);
                if (!string.IsNullOrWhiteSpace(root))
                    return root.EndsWith("\\", StringComparison.Ordinal) ? root : (root + "\\");
            }
            catch { }
            return @"C:\";
        }

        private static string ResolveSystemDriveLabel(string root)
        {
            char letter = (!string.IsNullOrEmpty(root) && char.IsLetter(root[0])) ? char.ToUpperInvariant(root[0]) : 'C';
            return letter + " 盘";
        }

        private static bool HasOrcaIntegration
        {
            get
            {
                return Config != null
                    && !string.IsNullOrWhiteSpace(Config.OrcaCliPath)
                    && !string.IsNullOrWhiteSpace(Config.BotName)
                    && File.Exists(Config.OrcaCliPath);
            }
        }

        private static bool IsValidWebhookUrl(string url)
        {
            Uri parsed;
            return !string.IsNullOrWhiteSpace(url)
                && Uri.TryCreate(url.Trim(), UriKind.Absolute, out parsed)
                && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);
        }

        private static double GetEffectiveDiskWarnGb(double sysTotalGb)
        {
            double byPct = sysTotalGb > 0 ? Math.Round(sysTotalGb * Config.Thresholds.CDriveWarnPct / 100.0, 1) : Config.Thresholds.CDriveWarnGb;
            return Math.Max(4.0, Math.Min(Config.Thresholds.CDriveWarnGb, byPct));
        }

        private static double GetEffectiveDiskCriticalGb(double sysTotalGb)
        {
            double byPct = sysTotalGb > 0 ? Math.Round(sysTotalGb * Config.Thresholds.CDriveCriticalPct / 100.0, 1) : Config.Thresholds.CDriveCriticalGb;
            return Math.Max(2.0, Math.Min(Config.Thresholds.CDriveCriticalGb, byPct));
        }

        private static double GetEffectiveCommitSpikeGb(double commitLimitGb)
        {
            double byPct = commitLimitGb > 0 ? Math.Round(commitLimitGb * Config.Thresholds.CommitSpikePct / 100.0, 1) : Config.Thresholds.CommitSpikeGb;
            return Math.Max(1.5, Math.Min(Config.Thresholds.CommitSpikeGb, byPct));
        }

        internal static bool IsMuteCurrentlyActive()
        {
            return IsMuteActive(ToUnixSeconds(DateTime.UtcNow));
        }

        internal static void ToggleMuteFromTray()
        {
            try
            {
                HandleMute(IsMuteCurrentlyActive() ? "off" : "1h");
            }
            catch (Exception ex)
            {
                LogError("ToggleMuteFromTray", ex);
            }
        }

        private static object TryGetScheduledTaskCom()
        {
            Type schedType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedType == null) return null;
            object svc = Activator.CreateInstance(schedType);
            schedType.InvokeMember("Connect", BindingFlags.InvokeMethod, null, svc, null);
            object folder = schedType.InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, svc, new object[] { "\\" });
            return folder.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, folder, new object[] { "PcMonAgent" });
        }

        internal static bool QueryStartupTaskEnabled()
        {
            try
            {
                object task = TryGetScheduledTaskCom();
                if (task != null)
                {
                    object enabledObj = task.GetType().InvokeMember("Enabled", BindingFlags.GetProperty, null, task, null);
                    return enabledObj is bool && (bool)enabledObj;
                }
            }
            catch { }
            return false;
        }

        internal static void ToggleStartupTaskFromTray()
        {
            bool targetEnable = !QueryStartupTaskEnabled();
            try
            {
                object task = TryGetScheduledTaskCom();
                if (task != null)
                {
                    task.GetType().InvokeMember("Enabled", BindingFlags.SetProperty, null, task, new object[] { targetEnable });
                    return;
                }
            }
            catch { }

            try
            {
                RunHiddenProcess("schtasks.exe", "/Change /TN \"PcMonAgent\" " + (targetEnable ? "/ENABLE" : "/DISABLE"), 5000);
            }
            catch (Exception ex)
            {
                LogError("ToggleStartupTask", ex);
            }
        }

        private static string GetCachedCpuLabel()
        {
            if (!string.IsNullOrEmpty(CachedCpuLabel)) return CachedCpuLabel;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    string raw = key != null ? Convert.ToString(key.GetValue("ProcessorNameString")) : "";
                    if (!string.IsNullOrEmpty(raw))
                    {
                        string s = raw.Replace("(R)", "").Replace("(TM)", "").Replace("(C)", "");
                        s = Regex.Replace(s, @"@.*$", "");
                        s = Regex.Replace(s, @"\b(CPU|Processor|\d+-Core)\b", "", RegexOptions.IgnoreCase);
                        s = Regex.Replace(s, @"^\s*(Intel|AMD)\s+(?=(Core|Ryzen|Xeon|EPYC))", "", RegexOptions.IgnoreCase);
                        s = Regex.Replace(s, @"\s+", " ").Trim();
                        if (!string.IsNullOrEmpty(s))
                        {
                            CachedCpuLabel = s;
                            return CachedCpuLabel;
                        }
                    }
                }
            }
            catch { }
            CachedCpuLabel = Environment.ProcessorCount + " 线程";
            return CachedCpuLabel;
        }

        private static string ShortenGpuName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Replace("(R)", "").Replace("(TM)", "");
            s = Regex.Replace(s, @"^\s*NVIDIA\s+GeForce\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"^\s*AMD\s+Radeon\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                RootDir = Directory.GetParent(exeDir.TrimEnd('\\', '/')).FullName;
                DataDir = Path.Combine(RootDir, "data");
                StateDir = Path.Combine(RootDir, "state");
                TicketsDir = Path.Combine(StateDir, "tickets");
                Directory.CreateDirectory(DataDir);
                Directory.CreateDirectory(StateDir);
                Directory.CreateDirectory(TicketsDir);

                int osBuild = GetOsBuildNumber();
                if (!Environment.Is64BitOperatingSystem || osBuild < 18362)
                {
                    string msg = string.Format(
                        CultureInfo.InvariantCulture,
                        "PcMonitor 仅支持 64 位 Windows 10 1903+ (Build >= 18362)，当前系统为 {0}-bit Build {1}。",
                        Environment.Is64BitOperatingSystem ? 64 : 32,
                        osBuild);
                    Native.AttachConsole(-1);
                    WriteCliResult(msg);
                    LogError("OsGuard", new PlatformNotSupportedException(msg));
                    return 2;
                }

                EnsureDataShards();
                LoadConfig();

                if (args == null || args.Length == 0)
                {
                    EnsureDaemonRunning();
                    OpenDashboard();
                    return 0;
                }

                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--act" || cmd == "--mute" || cmd == "--status" || cmd == "--once" || cmd == "--now" || cmd == "--disk-scan" || cmd == "--restore-baseline" || cmd == "--register-shortcut" || cmd == "--uri")
                {
                    Native.AttachConsole(-1);
                }
                if (cmd == "--register-shortcut")
                {
                    if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
                    {
                        WriteCliResult("用法：PcMonAgent.exe --register-shortcut <lnkPath>");
                        return 1;
                    }
                    bool created = Native.CreateShortcutWithAumid(
                        args[1].Trim(),
                        Assembly.GetExecutingAssembly().Location,
                        RootDir,
                        "PcMonitor System Health Monitor",
                        "PcMonitor");
                    return created ? 0 : 1;
                }
                if (cmd == "--restore-baseline")
                {
                    return HandleCliRestoreBaseline();
                }
                if (cmd == "--disk-scan")
                {
                    DiskScanReport rep = RunDiskSuggestionScan();
                    WriteCliResult(string.Format(CultureInfo.InvariantCulture, "{0}建议项扫描完成：共 {1} 项可清理，合计 {2:0.00} GB。", SystemDriveLabel, rep.Items.Count, rep.TotalReclaimGb));
                    return 0;
                }
                if (cmd == "--uri")
                {
                    if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
                    {
                        WriteCliResult("用法：PcMonAgent.exe --uri <pcmon://...>");
                        return 1;
                    }
                    return HandleProtocolUri(args[1]);
                }
                if (cmd == "--act")
                {
                    if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
                    {
                        WriteCliResult("用法：PcMonAgent.exe --act <#1|#2|#3> [extra]");
                        return 1;
                    }
                    string extra = args.Length >= 3 ? args[2] : "";
                    return HandleCliAct(args[1], extra);
                }
                if (cmd == "--mute")
                {
                    string dur = args.Length >= 2 ? args[1] : "1h";
                    return HandleMute(dur);
                }
                if (cmd == "--once" || cmd == "--now")
                {
                    bool forceNotifyTest = args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase));
                    return RunSingleSampleCli(forceNotifyTest);
                }
                if (cmd == "--status")
                {
                    return PrintStatus();
                }
                if (cmd == "--daemon")
                {
                    bool noTray = args.Any(a => string.Equals(a, "--no-tray", StringComparison.OrdinalIgnoreCase));
                    return RunDaemon(noTray);
                }

                EnsureDaemonRunning();
                OpenDashboard();
                return 0;
            }
            catch (Exception ex)
            {
                LogError("MainFatal", ex);
                return 1;
            }
        }

        private static void EnsureDataShards()
        {
            string prev = Path.Combine(DataDir, "samples-prev.js");
            string curr = Path.Combine(DataDir, "samples-curr.js");
            string evts = Path.Combine(DataDir, "events-curr.js");
            string diskJs = Path.Combine(StateDir, "disk-suggestions.js");
            if (!File.Exists(prev)) File.WriteAllText(prev, "", Encoding.UTF8);
            if (!File.Exists(curr)) File.WriteAllText(curr, "", Encoding.UTF8);
            if (!File.Exists(evts)) File.WriteAllText(evts, "", Encoding.UTF8);
            if (!File.Exists(diskJs)) File.WriteAllText(diskJs, "window.PCMON_DISK=null;\r\n", Encoding.UTF8);
        }

        private static List<string> MergeBuiltInList(List<string> configured, IReadOnlyList<string> builtIn)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> merged = new List<string>();
            if (configured != null)
            {
                foreach (string item in configured)
                {
                    string s = (item ?? "").Trim();
                    if (s.Length > 0 && seen.Add(s)) merged.Add(s);
                }
            }
            foreach (string item in builtIn)
            {
                if (seen.Add(item)) merged.Add(item);
            }
            return merged;
        }

        private static void LoadConfig()
        {
            string cfgPath = Path.Combine(RootDir, "config.json");
            if (File.Exists(cfgPath))
            {
                try
                {
                    Config = Json.Deserialize<MonConfig>(File.ReadAllText(cfgPath, Encoding.UTF8));
                }
                catch
                {
                    Config = new MonConfig();
                }
            }
            else
            {
                Config = new MonConfig();
            }
            if (Config == null) Config = new MonConfig();
            if (Config.Thresholds == null) Config.Thresholds = new ThresholdConfig();
            if (Config.CustomCleanDirs == null) Config.CustomCleanDirs = new List<CustomCleanDirConfig>();
            if (Config.CompilerProcesses == null) Config.CompilerProcesses = new List<string>();
            if (Config.SafeTempSubfolders == null) Config.SafeTempSubfolders = new List<string>();
            Config.ProtectedProcesses = MergeBuiltInList(Config.ProtectedProcesses, BuiltInProtectedProcesses);
            Config.BrowsersAndEditors = MergeBuiltInList(Config.BrowsersAndEditors, BuiltInBrowsersAndEditors);
            if (Config.Port < 1024 || Config.Port > 65500) Config.Port = DefaultUiPort;
        }

        private static string GenerateMemoryWriteToken()
        {
            byte[] rnd = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rnd);
            StringBuilder sb = new StringBuilder(32);
            foreach (byte b in rnd) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        private static bool IsDaemonMutexAlive()
        {
            try
            {
                Mutex existing;
                if (Mutex.TryOpenExisting(DaemonMutexName, out existing))
                {
                    existing.Dispose();
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryPingLocalUi(int port, int timeoutMs)
        {
            try
            {
                using (TcpClient tcp = new TcpClient())
                {
                    IAsyncResult ar = tcp.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    tcp.EndConnect(ar);
                    tcp.ReceiveTimeout = timeoutMs;
                    tcp.SendTimeout = timeoutMs;
                    using (NetworkStream ns = tcp.GetStream())
                    {
                        byte[] req = Encoding.ASCII.GetBytes(
                            string.Format("GET /api/ping HTTP/1.1\r\nHost: 127.0.0.1:{0}\r\nConnection: close\r\n\r\n", port));
                        ns.Write(req, 0, req.Length);
                        ns.Flush();
                        byte[] buf = new byte[256];
                        int n = ns.Read(buf, 0, buf.Length);
                        if (n <= 0) return false;
                        string resp = Encoding.ASCII.GetString(buf, 0, n);
                        return resp.IndexOf("200 OK", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureDaemonRunning()
        {
            int curPort = ReadActivePort();
            if (IsDaemonMutexAlive() && TryPingLocalUi(curPort, 250))
                return;

            if (!IsDaemonMutexAlive())
            {
                try
                {
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = "--daemon",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });
                }
                catch (Exception ex)
                {
                    LogError("EnsureDaemonRunning", ex);
                    return;
                }
            }

            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 1500)
            {
                if (TryPingLocalUi(ReadActivePort(), 180))
                    return;
                Thread.Sleep(100);
            }
        }

        private static int RunDaemon(bool noTrayArg)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, DaemonMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalDaemonSample();
                    return 0;
                }

                string legacyTokenPath = Path.Combine(StateDir, "disk-token.txt");
                try { if (File.Exists(legacyTokenPath)) File.Delete(legacyTokenPath); } catch { }

                SessionWriteToken = GenerateMemoryWriteToken();
                DaemonStopRequested = false;

                using (EventWaitHandle wakeEvt = new EventWaitHandle(false, EventResetMode.AutoReset, DaemonWakeEventName))
                {
                    ActiveListener = StartLocalUiServer(wakeEvt);

                    Thread trayThread = null;
                    if (Config.ShowTrayIcon && !noTrayArg)
                    {
                        trayThread = new Thread(() =>
                        {
                            try
                            {
                                Application.EnableVisualStyles();
                                using (TrayApplicationContext ctx = new TrayApplicationContext(wakeEvt, () =>
                                {
                                    DaemonStopRequested = true;
                                    try { wakeEvt.Set(); } catch { }
                                }))
                                {
                                    ActiveTray = ctx;
                                    Application.Run(ctx);
                                }
                            }
                            catch (Exception ex)
                            {
                                LogError("TrayThread", ex);
                            }
                            finally
                            {
                                ActiveTray = null;
                            }
                        });
                        trayThread.IsBackground = true;
                        trayThread.SetApartmentState(ApartmentState.STA);
                        trayThread.Start();
                    }

                    MaybeRefreshDiskSuggestions(6.0);
                    Native.GetSystemTimes(out PrevSysIdle, out PrevSysKernel, out PrevSysUser);
                    int dummyCount;
                    QueryAllProcesses(0, out dummyCount);
                    Thread.Sleep(350);

                    try
                    {
                        while (!DaemonStopRequested)
                        {
                            int nextWaitSec = Config.SampleIntervalSeconds;
                            try
                            {
                                LoadConfig();
                                bool needQuickRecheck = ExecuteSampleCycle(false);
                                nextWaitSec = needQuickRecheck ? Config.CompileRecheckSeconds : Config.SampleIntervalSeconds;
                            }
                            catch (Exception ex)
                            {
                                LogError("DaemonCycle", ex);
                            }

                            if (DaemonStopRequested) break;
                            if (nextWaitSec < 15) nextWaitSec = 15;
                            Native.TrimOwnMemory();
                            wakeEvt.WaitOne(TimeSpan.FromSeconds(nextWaitSec));
                        }
                    }
                    finally
                    {
                        TrayApplicationContext tray = ActiveTray;
                        if (tray != null) tray.RequestExit();
                        if (ActiveListener != null) { try { ActiveListener.Stop(); } catch { } }
                        if (trayThread != null && trayThread.IsAlive)
                            trayThread.Join(1000);
                    }
                    return 0;
                }
            }
        }

        private static void SignalDaemonSample()
        {
            try
            {
                using (EventWaitHandle evt = EventWaitHandle.OpenExisting(DaemonWakeEventName))
                {
                    evt.Set();
                }
            }
            catch { }
        }

        private static int RunSingleSampleCli(bool selfTest)
        {
            Native.GetSystemTimes(out PrevSysIdle, out PrevSysKernel, out PrevSysUser);
            int dummy;
            QueryAllProcesses(0, out dummy);
            Thread.Sleep(400);
            ExecuteSampleCycle(selfTest);
            SignalDaemonSample();
            return PrintStatus();
        }

        private static bool ExecuteSampleCycle(bool selfTest)
        {
            DateTime nowUtc = DateTime.UtcNow;
            DateTime nowLocal = nowUtc.ToLocalTime();
            double elapsedSec = LastSampleUtc == DateTime.MinValue ? 0.4 : Math.Max(0.2, (nowUtc - LastSampleUtc).TotalSeconds);
            LastSampleUtc = nowUtc;

            MaybeRotateMonthlyShard(nowLocal);

            // 1. Global Memory & Commit (<0.05ms)
            Native.PERFORMANCE_INFORMATION perf;
            perf.cb = (uint)Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION));
            Native.GetPerformanceInfo(out perf, perf.cb);
            ulong pageSize = perf.PageSize.ToUInt64();
            double physTotalGb = Math.Round((perf.PhysicalTotal.ToUInt64() * pageSize) / 1073741824.0, 2);
            double physAvailGb = Math.Round((perf.PhysicalAvailable.ToUInt64() * pageSize) / 1073741824.0, 2);
            double physUsedGb = Math.Round(Math.Max(0, physTotalGb - physAvailGb), 2);
            double physPct = physTotalGb > 0 ? Math.Round(physUsedGb * 100.0 / physTotalGb, 1) : 0;

            double commitTotalGb = Math.Round((perf.CommitTotal.ToUInt64() * pageSize) / 1073741824.0, 2);
            double commitLimitGb = Math.Round((perf.CommitLimit.ToUInt64() * pageSize) / 1073741824.0, 2);
            double commitPct = commitLimitGb > 0 ? Math.Round(commitTotalGb * 100.0 / commitLimitGb, 1) : 0;
            double commitDeltaGb = PrevCommitGb > 0 ? Math.Round(commitTotalGb - PrevCommitGb, 2) : 0;
            PrevCommitGb = commitTotalGb;

            // 2. Global CPU (<0.01ms)
            long curIdle, curKernel, curUser;
            Native.GetSystemTimes(out curIdle, out curKernel, out curUser);
            long dIdle = curIdle - PrevSysIdle;
            long dKernel = curKernel - PrevSysKernel;
            long dUser = curUser - PrevSysUser;
            PrevSysIdle = curIdle;
            PrevSysKernel = curKernel;
            PrevSysUser = curUser;
            long dTotal = dKernel + dUser;
            long dBusy = Math.Max(0, (dKernel - dIdle) + dUser);
            double cpuPct = dTotal > 0 ? Math.Round(Math.Min(100.0, dBusy * 100.0 / dTotal), 1) : 0;

            // 3. GPU VRAM via in-process NVML (<0.1ms, 0 subprocess) with DXGI fallback
            double vramUsedGb, vramTotalGb;
            bool needGpuName = string.IsNullOrEmpty(CachedGpuName);
            string probedGpuName;
            bool hasGpu = Native.TryQueryNvmlVram(out vramUsedGb, out vramTotalGb, needGpuName, out probedGpuName);
            if (!hasGpu)
                hasGpu = Native.TryQueryGpuVram(out vramUsedGb, out vramTotalGb, out probedGpuName);
            if (needGpuName && !string.IsNullOrEmpty(probedGpuName))
                CachedGpuName = ShortenGpuName(probedGpuName);
            string gpuName = !string.IsNullOrEmpty(CachedGpuName) ? CachedGpuName : (hasGpu ? "GPU" : "");
            double vramPct = (hasGpu && vramTotalGb > 0) ? Math.Round(vramUsedGb * 100.0 / vramTotalGb, 1) : 0;

            ulong freeAvail, totalDisk, totalFree;
            Native.GetDiskFreeSpaceExW(SystemDriveRoot, out freeAvail, out totalDisk, out totalFree);
            double cFreeGb = Math.Round(freeAvail / 1073741824.0, 1);
            double cTotalGb = Math.Round(totalDisk / 1073741824.0, 1);
            bool isSharedVramOnly = (vramTotalGb <= 0.25);

            int procCount;
            List<ProcSnap> procs = QueryAllProcesses(elapsedSec, out procCount);

            uint fgPidU = 0;
            IntPtr fgHwnd = Native.GetForegroundWindow();
            if (fgHwnd != IntPtr.Zero) Native.GetWindowThreadProcessId(fgHwnd, out fgPidU);
            int fgPid = (int)fgPidU;

            bool isLocked = procs.Any(p => string.Equals(p.Name, "logonui", StringComparison.OrdinalIgnoreCase));
            double userIdleMin = GetUserIdleMinutes();
            int quns = 5;
            Native.SHQueryUserNotificationState(out quns);
            bool dndOrFullscreen = (quns != 5 /* QUNS_ACCEPTS_NOTIFICATIONS */);
            bool userAtDeskReachable = (!isLocked && userIdleMin < Config.Thresholds.UserAwayIdleMinutes && !dndOrFullscreen);

            CheckKernelStallEvents(nowUtc);
            RunSilentCourtesyHeal(procs, fgPid, physPct, nowLocal);
            CheckToastEscalations(nowUtc, commitPct, commitTotalGb, cFreeGb);

            List<ProcSnap> topCommitProcs = procs
                .Where(p => p.Pid > 4)
                .OrderByDescending(p => p.CommitBytes)
                .Take(4)
                .ToList();

            StringBuilder topSummary = new StringBuilder();
            for (int i = 0; i < topCommitProcs.Count; i++)
            {
                if (i > 0) topSummary.Append("|");
                ProcSnap tp = topCommitProcs[i];
                double gb = Math.Round(tp.CommitBytes / 1073741824.0, 2);
                topSummary.AppendFormat(CultureInfo.InvariantCulture, "{0}:{1:0.##}", SanitizeJsToken(tp.Name), gb);
            }

            long unixSec = ToUnixSeconds(nowUtc);
            string sampleLine = string.Format(
                CultureInfo.InvariantCulture,
                "PCMON.push([{0},{1:0.#},{2:0.#},{3:0.#},{4:0.#},{5:0.#},\"{6}\"]);\r\n",
                unixSec, cpuPct, physPct, commitPct, vramPct, cFreeGb, topSummary.ToString());
            File.AppendAllText(Path.Combine(DataDir, "samples-curr.js"), sampleLine, Encoding.UTF8);

            MaybeRefreshDiskSuggestions(6.0);
            WriteLiveStatus(nowLocal, cpuPct, physUsedGb, physTotalGb, physPct, commitTotalGb, commitLimitGb, commitPct, vramUsedGb, vramTotalGb, vramPct, cFreeGb, cTotalGb, GetCachedCpuLabel(), gpuName, procCount, isLocked, userIdleMin, quns, topCommitProcs);

            bool compilerActive = procs.Any(p => IsInList(p.Name, Config.CompilerProcesses) && p.CpuPct > 3.0);
            bool needQuickRecheck = EvaluateAndDispatchAlerts(
                nowUtc, nowLocal, procs,
                cpuPct, physPct, commitPct, commitTotalGb, commitLimitGb, commitDeltaGb,
                vramPct, vramUsedGb, isSharedVramOnly, cFreeGb, cTotalGb,
                compilerActive, userAtDeskReachable, isLocked, dndOrFullscreen);

            if (selfTest)
            {
                string summaryDetail = string.Format(
                    CultureInfo.InvariantCulture,
                    "采样成功：CPU {0}% | 物理内存 {1}/{2}GB ({3}%) | Commit {4}/{5}GB ({6}%) | 显存 {7}/{8}GB | {9}余 {10}GB",
                    cpuPct, physUsedGb, physTotalGb, physPct, commitTotalGb, commitLimitGb, commitPct, vramUsedGb, vramTotalGb, SystemDriveLabel, cFreeGb);
                AppendEvent(nowLocal, "info", "端到端自检采样", summaryDetail);

                if (!HasOrcaIntegration && IsValidWebhookUrl(Config.WebhookUrl))
                {
                    AlertRecord testAlert = new AlertRecord
                    {
                        Id = "TEST" + nowLocal.ToString("HHmmss"),
                        Category = "selftest",
                        Severity = "info",
                        Title = "PcMonitor 自检通知",
                        Line1 = string.Format(CultureInfo.InvariantCulture, "Commit {0:0.0}/{1:0.0}G ({2:0.#}%) · 物理 {3:0.#}%", commitTotalGb, commitLimitGb, commitPct, physPct),
                        Line2 = string.Format(CultureInfo.InvariantCulture, "CPU {0:0.#}% · {1}余 {2:0.0}G", cpuPct, SystemDriveLabel, cFreeGb),
                        Line3 = "通用 Webhook 通道连通性自检",
                        CreatedAt = nowLocal.ToString("yyyy-MM-dd HH:mm:ss"),
                        Options = new List<AlertOption>()
                    };
                    PostWebhookAlert(testAlert, false);
                }
            }

            return needQuickRecheck;
        }

        private static List<ProcSnap> QueryAllProcesses(double elapsedSec, out int totalCount)
        {
            totalCount = 0;
            int bufSize = 512 * 1024;
            IntPtr procBuf = IntPtr.Zero;
            try
            {
                procBuf = Marshal.AllocHGlobal(bufSize);
                int retLen;
                int status = Native.NtQuerySystemInformation(5 /* SystemProcessInformation */, procBuf, bufSize, out retLen);
                while (status == unchecked((int)0xC0000004) /* STATUS_INFO_LENGTH_MISMATCH */)
                {
                    int nextSize = Math.Max(bufSize * 2, retLen + 65536);
                    IntPtr nextBuf = Marshal.AllocHGlobal(nextSize);
                    Marshal.FreeHGlobal(procBuf);
                    procBuf = nextBuf;
                    bufSize = nextSize;
                    status = Native.NtQuerySystemInformation(5, procBuf, bufSize, out retLen);
                }

                List<ProcSnap> result = new List<ProcSnap>(256);
                if (status < 0) return result;

                int cpuCount = Math.Max(1, Environment.ProcessorCount);
                double maxTicksWindow = elapsedSec * 10000000.0 * cpuCount;
                DateTime nowUtc = DateTime.UtcNow;
                HashSet<int> alivePids = new HashSet<int>();

                IntPtr cur = procBuf;
                while (true)
                {
                    totalCount++;
                    int nextOffset = Marshal.ReadInt32(cur, 0x00);
                    long createTime = Marshal.ReadInt64(cur, 0x20);
                    long userTime = Marshal.ReadInt64(cur, 0x28);
                    long kernelTime = Marshal.ReadInt64(cur, 0x30);
                    ushort nameLen = (ushort)Marshal.ReadInt16(cur, 0x38);
                    IntPtr namePtr = Marshal.ReadIntPtr(cur, 0x40);
                    int pid = (int)Marshal.ReadInt64(cur, 0x50);
                    int ppid = (int)Marshal.ReadInt64(cur, 0x58);
                    long wsSize = Marshal.ReadInt64(cur, 0x90);
                    long commitBytes = Marshal.ReadInt64(cur, 0xB8);
                    long readBytes = Marshal.ReadInt64(cur, 0xE8);
                    long writeBytes = Marshal.ReadInt64(cur, 0xF0);

                    string rawName = (namePtr != IntPtr.Zero && nameLen > 0)
                        ? Marshal.PtrToStringUni(namePtr, nameLen / 2)
                        : (pid == 0 ? "Idle" : "System");
                    if (rawName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        rawName = rawName.Substring(0, rawName.Length - 4);

                    long totalCpu = userTime + kernelTime;
                    long totalIo = readBytes + writeBytes;
                    double procCpuPct = 0;
                    double idleMin = 0;

                    if (pid > 4)
                    {
                        alivePids.Add(pid);
                        PrevProcState prev;
                        if (ProcHistory.TryGetValue(pid, out prev) && prev.CreateTime == createTime)
                        {
                            long dCpu = Math.Max(0, totalCpu - prev.CpuTicks);
                            long dIo = Math.Max(0, totalIo - prev.IoBytes);
                            procCpuPct = maxTicksWindow > 0 ? Math.Round(Math.Min(100.0, dCpu * 100.0 / maxTicksWindow), 1) : 0;
                            if (dCpu > 2000000 || dIo > 65536)
                                prev.LastActiveUtc = nowUtc;
                            idleMin = Math.Round((nowUtc - prev.LastActiveUtc).TotalMinutes, 1);
                            prev.CpuTicks = totalCpu;
                            prev.IoBytes = totalIo;
                            if (procCpuPct >= Config.Thresholds.CpuBgProcEcoPct)
                                prev.HighCpuStreak++;
                            else
                                prev.HighCpuStreak = 0;
                        }
                        else
                        {
                            ProcHistory[pid] = new PrevProcState
                            {
                                CreateTime = createTime,
                                CpuTicks = totalCpu,
                                IoBytes = totalIo,
                                LastActiveUtc = nowUtc,
                                HighCpuStreak = 0
                            };
                        }
                    }

                    result.Add(new ProcSnap
                    {
                        Pid = pid,
                        ParentPid = ppid,
                        Name = rawName,
                        CreateTime = createTime,
                        CpuTicks = totalCpu,
                        WorkingSet = wsSize,
                        CommitBytes = commitBytes,
                        IoBytes = totalIo,
                        CpuPct = procCpuPct,
                        IdleMinutes = idleMin,
                        Worktree = ""
                    });

                    if (nextOffset == 0) break;
                    cur = IntPtr.Add(cur, nextOffset);
                }

                List<int> dead = ProcHistory.Keys.Where(k => !alivePids.Contains(k)).ToList();
                foreach (int d in dead) ProcHistory.Remove(d);

                return result;
            }
            finally
            {
                if (procBuf != IntPtr.Zero) Marshal.FreeHGlobal(procBuf);
            }
        }

        private static void RunSilentCourtesyHeal(List<ProcSnap> procs, int fgPid, double physPct, DateTime nowLocal)
        {
            string ledgerPath = Path.Combine(StateDir, "throttle-ledger.json");
            List<ThrottleEntry> ledger = LoadJsonOrDefault(ledgerPath, new List<ThrottleEntry>());
            Dictionary<int, ProcSnap> byPid = procs.Where(p => p.Pid > 4).GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
            bool changed = false;

            // 1. Restore any throttled process that exited, moved to foreground, or cooled down
            for (int i = ledger.Count - 1; i >= 0; i--)
            {
                ThrottleEntry e = ledger[i];
                ProcSnap live;
                if (!byPid.TryGetValue(e.Pid, out live) || live.CreateTime != e.CreateTime)
                {
                    ledger.RemoveAt(i);
                    changed = true;
                    continue;
                }
                bool isFg = (e.Pid == fgPid);
                bool cpuCooled = e.EcoQoS && live.CpuPct < 3.0;
                bool ramRelieved = e.LowMem && physPct < (Config.Thresholds.PhysRamLowPrioPct - 8.0);
                if (isFg || cpuCooled || ramRelieved)
                {
                    if (e.EcoQoS) Native.SetEcoQoS(e.Pid, e.CreateTime, false);
                    if (e.LowMem) Native.SetLowMemoryPriority(e.Pid, false);
                    ledger.RemoveAt(i);
                    changed = true;
                }
            }

            // 2. Apply EcoQoS (E-Core routing) to sustained non-foreground, non-protected CPU hogs
            foreach (ProcSnap p in procs)
            {
                if (p.Pid <= 4 || p.Pid == fgPid) continue;
                if (IsInList(p.Name, Config.ProtectedProcesses)) continue;

                PrevProcState hist;
                if (ProcHistory.TryGetValue(p.Pid, out hist) && hist.HighCpuStreak >= 2)
                {
                    if (!ledger.Any(x => x.Pid == p.Pid && x.CreateTime == p.CreateTime && x.EcoQoS))
                    {
                        if (Native.SetEcoQoS(p.Pid, p.CreateTime, true))
                        {
                            ledger.Add(new ThrottleEntry
                            {
                                Pid = p.Pid,
                                CreateTime = p.CreateTime,
                                Name = p.Name,
                                EcoQoS = true,
                                LowMem = false,
                                AppliedAt = nowLocal.ToString("yyyy-MM-dd HH:mm:ss")
                            });
                            changed = true;
                            AppendEvent(nowLocal, "heal",
                                HasHybridCores ? "静默 EcoQoS 能效核导流" : "静默 EcoQoS 效能模式限流",
                                string.Format(CultureInfo.InvariantCulture,
                                    HasHybridCores
                                        ? "后台 {0} (PID {1}) 连续高占 CPU ({2}%)，已自动导流至 E 核保障前台满血，切回前台自动恢复"
                                        : "后台 {0} (PID {1}) 连续高占 CPU ({2}%)，已自动开启 EcoQoS 效能模式限流保障前台算力，切回前台自动恢复",
                                    p.Name, p.Pid, p.CpuPct));
                        }
                    }
                }
            }

            // 3. Apply MEMORY_PRIORITY_LOW (zero forced hard page-faults) when Physical RAM >= 80%
            if (physPct >= Config.Thresholds.PhysRamLowPrioPct)
            {
                var coldCandidates = procs
                    .Where(p => p.Pid > 4 && p.Pid != fgPid
                        && p.IdleMinutes >= Config.Thresholds.IdleProcessMinutes
                        && p.WorkingSet > (300L * 1024 * 1024)
                        && !IsInList(p.Name, Config.ProtectedProcesses)
                        && !IsInList(p.Name, Config.BrowsersAndEditors))
                    .OrderByDescending(p => p.WorkingSet)
                    .Take(3);

                foreach (ProcSnap c in coldCandidates)
                {
                    if (!ledger.Any(x => x.Pid == c.Pid && x.CreateTime == c.CreateTime && x.LowMem))
                    {
                        if (Native.SetLowMemoryPriority(c.Pid, true))
                        {
                            ledger.Add(new ThrottleEntry
                            {
                                Pid = c.Pid,
                                CreateTime = c.CreateTime,
                                Name = c.Name,
                                EcoQoS = false,
                                LowMem = true,
                                AppliedAt = nowLocal.ToString("yyyy-MM-dd HH:mm:ss")
                            });
                            changed = true;
                            AppendEvent(nowLocal, "heal", "静默冷内存低优礼让",
                                string.Format(CultureInfo.InvariantCulture, "物理内存达 {0}%，已将闲置 {1} 分钟的 {2} ({3:0.0}GB) 标记为低内存优先级（切回 0 卡顿）",
                                physPct, c.IdleMinutes, c.Name, c.WorkingSet / 1073741824.0));
                        }
                    }
                }
            }

            if (changed)
                SaveJson(ledgerPath, ledger);
        }

        private static string PendingDebounceCategory = "";

        private static bool EvaluateAndDispatchAlerts(
            DateTime nowUtc, DateTime nowLocal, List<ProcSnap> procs,
            double cpuPct, double physPct, double commitPct, double commitTotalGb, double commitLimitGb, double commitDeltaGb,
            double vramPct, double vramUsedGb, bool isSharedVramOnly, double cFreeGb, double cTotalGb,
            bool compilerActive, bool userAtDeskReachable, bool isLocked, bool dndOrFullscreen)
        {
            long nowUnix = ToUnixSeconds(nowUtc);
            bool isMuted = IsMuteActive(nowUnix);
            double effectiveDiskWarnGb = GetEffectiveDiskWarnGb(cTotalGb);
            double effectiveDiskCriticalGb = GetEffectiveDiskCriticalGb(cTotalGb);
            double effectiveCommitSpikeGb = GetEffectiveCommitSpikeGb(commitLimitGb);

            string category = null;
            string severity = null;

            if (commitPct >= Config.Thresholds.CommitCriticalPct)
            {
                category = "commit";
                severity = "critical";
            }
            else if (commitPct >= Config.Thresholds.CommitWarnPct && !isMuted)
            {
                category = "commit";
                severity = "warn";
            }
            else if (cFreeGb < effectiveDiskCriticalGb)
            {
                category = "disk";
                severity = "critical";
            }
            else if (cFreeGb < effectiveDiskWarnGb && !isMuted)
            {
                category = "disk";
                severity = "warn";
            }
            else if (physPct >= Config.Thresholds.PhysRamCriticalPct || (physPct >= Config.Thresholds.PhysRamWarnPct && !isMuted))
            {
                category = "ram";
                severity = physPct >= Config.Thresholds.PhysRamCriticalPct ? "critical" : "warn";
            }
            else if (!isSharedVramOnly && (vramPct >= Config.Thresholds.VramCriticalPct || (vramPct >= Config.Thresholds.VramWarnPct && !isMuted)))
            {
                category = "vram";
                severity = vramPct >= Config.Thresholds.VramCriticalPct ? "critical" : "warn";
            }
            else if (cpuPct >= Config.Thresholds.CpuTotalCriticalPct || (cpuPct >= Config.Thresholds.CpuTotalWarnPct && !isMuted))
            {
                category = "cpu";
                severity = cpuPct >= Config.Thresholds.CpuTotalCriticalPct ? "critical" : "warn";
            }

            if (category == null)
            {
                PendingDebounceCategory = "";
                return false;
            }

            if (severity == "warn" && compilerActive && PendingDebounceCategory != category)
            {
                PendingDebounceCategory = category;
                return true;
            }
            PendingDebounceCategory = "";

            if (IsInCooldown(category, severity, commitTotalGb, commitDeltaGb, effectiveCommitSpikeGb, nowUnix))
                return false;

            AlertRecord alert = BuildDeterministicAlert(
                nowUtc, nowLocal, category, severity, procs,
                cpuPct, physPct, commitPct, commitTotalGb, commitLimitGb, vramPct, vramUsedGb, cFreeGb);

            SavePendingAlert(alert);
            RecordCooldown(category, severity, commitTotalGb, nowUnix);

            AppendEvent(nowLocal, severity == "critical" ? "critical" : "warn", alert.Title, alert.Line1 + " · " + alert.Line2);

            bool sendToast = userAtDeskReachable || (!isLocked && severity == "critical");
            bool sendRemote = !userAtDeskReachable || severity == "critical";

            if (sendToast)
            {
                ShowInteractiveAlertToast(alert);
                alert.ToastSent = true;
            }
            if (sendRemote)
            {
                if (SendRemoteAlert(alert, false))
                    alert.FeishuSent = true;
            }
            UpdatePendingAlert(alert);
            return false;
        }

        private static AlertRecord BuildDeterministicAlert(
            DateTime nowUtc, DateTime nowLocal, string category, string severity, List<ProcSnap> procs,
            double cpuPct, double physPct, double commitPct, double commitTotalGb, double commitLimitGb,
            double vramPct, double vramUsedGb, double cFreeGb)
        {
            string id = "A" + nowLocal.ToString("HHmmss");
            AlertRecord rec = new AlertRecord
            {
                Id = id,
                Category = category,
                Severity = severity,
                Status = "pending",
                TriggerMetricPct = commitPct,
                TriggerCommitGb = commitTotalGb,
                CreatedAt = nowLocal.ToString("yyyy-MM-dd HH:mm:ss"),
                CreatedUnix = ToUnixSeconds(nowUtc),
                ToastTag = "pcmon-" + category,
                Options = new List<AlertOption>()
            };

            if (category == "disk")
            {
                double tempEstGb = EstimateTopLevelTempGb();
                rec.Title = severity == "critical" ? ("🚨 " + SystemDriveLabel + "空间紧急告警") : ("⚠️ " + SystemDriveLabel + "可用空间偏低");
                rec.Line1 = string.Format(CultureInfo.InvariantCulture, "① {0}仅剩 {1:0.0} GB", SystemDriveLabel, cFreeGb);
                rec.Line2 = string.Format(CultureInfo.InvariantCulture, "② %TEMP% 约占 {0:0.0} GB（自动跳过活跃占用与近期升级包）", tempEstGb);
                rec.Line3 = "③ 动作：安全清理超 7 天无锁纯临时子项";

                rec.Options.Add(new AlertOption
                {
                    Code = "#1",
                    ShortLabel = "清旧临时项",
                    Description = "安全清理 %TEMP% 中超 7 天未修改且无锁的白名单临时文件",
                    ActionType = "clean_temp",
                    ExpectedFreeGb = Math.Round(tempEstGb * 0.5, 1)
                });
            }
            else
            {
                Dictionary<int, ProcSnap> pidMap = procs.Where(p => p.Pid > 4).GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
                ProcSnap culprit = SelectActionableCulprit(procs, pidMap, category);
                EnrichWorktreeTag(culprit);

                string wtSuffix = string.IsNullOrEmpty(culprit.Worktree) ? "" : (" [wt:" + culprit.Worktree + "]");
                double culpritGb = Math.Round(Math.Max(culprit.CommitBytes, culprit.WorkingSet) / 1073741824.0, 1);
                bool canKillSafely = !IsInList(culprit.Name, Config.ProtectedProcesses) && !IsInList(culprit.Name, Config.BrowsersAndEditors);

                rec.Title = severity == "critical" ? "🚨 系统资源逼近红线" : "⚠️ 本机负载异常提醒";
                if (category == "commit" || category == "ram")
                {
                    rec.Line1 = string.Format(CultureInfo.InvariantCulture, "① Commit {0:0.0}/{1:0.0}G ({2:0.#}%) · 物理 {3:0.#}%", commitTotalGb, commitLimitGb, commitPct, physPct);
                }
                else if (category == "vram")
                {
                    rec.Line1 = string.Format(CultureInfo.InvariantCulture, "① 显存已占 {0:0.0}G ({1:0.#}%) · Commit {2:0.#}%", vramUsedGb, vramPct, commitPct);
                }
                else
                {
                    rec.Line1 = string.Format(CultureInfo.InvariantCulture, "① 整机 CPU {0:0.#}% · Commit {1:0.#}%", cpuPct, commitPct);
                }

                rec.Line2 = string.Format(CultureInfo.InvariantCulture, "② 高占：{0}{1} 占 {2:0.0}G / CPU {3:0.#}%", culprit.Name, wtSuffix, culpritGb, culprit.CpuPct);

                if (canKillSafely && category != "cpu")
                {
                    rec.Line3 = string.Format(CultureInfo.InvariantCulture, "③ 建议：结束 {0} (PID {1}) 回收 ~{2:0.0}G", culprit.Name, culprit.Pid, culpritGb);
                    rec.Options.Add(new AlertOption
                    {
                        Code = "#1",
                        ShortLabel = string.Format(CultureInfo.InvariantCulture, "回收 {0:0.0}G", culpritGb),
                        Description = string.Format(CultureInfo.InvariantCulture, "校验创建时间后结束 {0}{1} (PID {2})", culprit.Name, wtSuffix, culprit.Pid),
                        ActionType = "kill_proc",
                        TargetPid = culprit.Pid,
                        TargetCreateTime = culprit.CreateTime,
                        TargetName = culprit.Name + wtSuffix,
                        ExpectedFreeGb = culpritGb
                    });
                }
                else
                {
                    rec.Line3 = string.Format(
                        CultureInfo.InvariantCulture,
                        HasHybridCores
                            ? "③ 建议：对 {0} 开启 EcoQoS 限制至能效核并降内存优先级"
                            : "③ 建议：对 {0} 开启 EcoQoS 效能模式限流并降内存优先级",
                        culprit.Name);
                    rec.Options.Add(new AlertOption
                    {
                        Code = "#1",
                        ShortLabel = HasHybridCores ? "限制至E核" : "EcoQoS限流",
                        Description = string.Format(
                            CultureInfo.InvariantCulture,
                            HasHybridCores
                                ? "将 {0}{1} (PID {2}) 导流至能效核并设为低内存优先级"
                                : "对 {0}{1} (PID {2}) 开启 EcoQoS 效能模式限流并设为低内存优先级",
                            culprit.Name, wtSuffix, culprit.Pid),
                        ActionType = "throttle_proc",
                        TargetPid = culprit.Pid,
                        TargetCreateTime = culprit.CreateTime,
                        TargetName = culprit.Name + wtSuffix,
                        ExpectedFreeGb = 0
                    });
                }
            }

            if (HasOrcaIntegration)
            {
                rec.Options.Add(new AlertOption
                {
                    Code = "#2",
                    ShortLabel = "AI深查",
                    Description = string.Format("生成 ≤300 Token 脱敏快照，唤醒 {0} 深度诊断", Config.BotName),
                    ActionType = "ai_diagnose"
                });
            }

            rec.Options.Add(new AlertOption
            {
                Code = "#3",
                ShortLabel = "忽略30m",
                Description = "忽略当前提醒 30 分钟（恶化至紧急线自动破冰）",
                ActionType = "ignore"
            });

            return rec;
        }

        private static ProcSnap SelectActionableCulprit(List<ProcSnap> procs, Dictionary<int, ProcSnap> pidMap, string category)
        {
            var valid = procs.Where(p => p.Pid > 4 && !string.Equals(p.Name, "Memory Compression", StringComparison.OrdinalIgnoreCase)).ToList();
            if (valid.Count == 0) return new ProcSnap { Pid = 0, Name = "System" };

            if (category == "cpu")
            {
                var nonProtCpu = valid.Where(p => !IsInList(p.Name, Config.ProtectedProcesses)).OrderByDescending(p => p.CpuPct).FirstOrDefault();
                return nonProtCpu ?? valid.OrderByDescending(p => p.CpuPct).First();
            }

            // Prefer orphaned/idle non-protected heavy Commit hogs first, otherwise top non-core Commit hog
            var orphanHeavy = valid
                .Where(p => !IsInList(p.Name, Config.ProtectedProcesses)
                    && !IsInList(p.Name, Config.BrowsersAndEditors)
                    && p.CommitBytes > (512L * 1024 * 1024)
                    && IsOriginalParentExited(p, pidMap)
                    && p.IdleMinutes >= 15)
                .OrderByDescending(p => p.CommitBytes)
                .FirstOrDefault();

            if (orphanHeavy != null) return orphanHeavy;

            var topKillable = valid
                .Where(p => !IsInList(p.Name, Config.ProtectedProcesses) && !IsInList(p.Name, Config.BrowsersAndEditors))
                .OrderByDescending(p => p.CommitBytes)
                .FirstOrDefault();

            if (topKillable != null && topKillable.CommitBytes > (700L * 1024 * 1024))
                return topKillable;

            return valid.OrderByDescending(p => p.CommitBytes).First();
        }

        private static bool IsOriginalParentExited(ProcSnap child, Dictionary<int, ProcSnap> pidMap)
        {
            if (child.ParentPid <= 4) return false;
            ProcSnap parent;
            if (!pidMap.TryGetValue(child.ParentPid, out parent)) return true;
            // Windows PID reuse rule: if current holder of ParentPid started AFTER child, original parent is dead!
            return parent.CreateTime > child.CreateTime;
        }

        private static void EnrichWorktreeTag(ProcSnap p)
        {
            if (p == null || p.Pid <= 4) return;
            try
            {
                // Targeted single-PID WMI query ONLY on alert trigger (0 daily polling cost)
                using (var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT CommandLine, ExecutablePath FROM Win32_Process WHERE ProcessId = " + p.Pid))
                {
                    foreach (var obj in searcher.Get())
                    {
                        string cmd = Convert.ToString(obj["CommandLine"]) ?? "";
                        string exe = Convert.ToString(obj["ExecutablePath"]) ?? "";
                        string combined = cmd + " " + exe;
                        Match m = Regex.Match(combined, @"worktrees[\\/][^\\/]+[\\/](?<wt>[A-Za-z0-9._\-]+)", RegexOptions.IgnoreCase);
                        if (m.Success)
                        {
                            p.Worktree = m.Groups["wt"].Value;
                            return;
                        }
                        Match mRepo = Regex.Match(combined, @"Workspace[\\/]code[\\/](?<rp>[A-Za-z0-9._\-]+)", RegexOptions.IgnoreCase);
                        if (mRepo.Success)
                        {
                            p.Worktree = mRepo.Groups["rp"].Value;
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        private static string IssueTicket(string alertId, string optionCode)
        {
            byte[] rnd = new byte[12];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rnd);
            StringBuilder sb = new StringBuilder(24);
            foreach (byte b in rnd) sb.Append(b.ToString("x2"));
            string token = sb.ToString();

            TicketRecord t = new TicketRecord
            {
                Ticket = token,
                AlertId = alertId,
                OptionCode = optionCode,
                ExpiresUnix = ToUnixSeconds(DateTime.UtcNow.AddMinutes(30))
            };
            SaveJson(Path.Combine(TicketsDir, token + ".json"), t);
            return token;
        }

        private static void ShowInteractiveAlertToast(AlertRecord alert)
        {
            try
            {
                string tOpen = IssueTicket(alert.Id, "OPEN");
                string scenarioAttr = alert.Severity == "critical" ? " scenario=\"alarm\"" : "";

                StringBuilder actionsXml = new StringBuilder();
                if (alert.Options != null)
                {
                    foreach (AlertOption opt in alert.Options)
                    {
                        string ticket = IssueTicket(alert.Id, opt.Code);
                        actionsXml.AppendFormat(
                            "<action content=\"{0}\" arguments=\"pcmon://act/{1}\" activationType=\"protocol\"/>",
                            XmlEscape(opt.ShortLabel),
                            XmlEscape(ticket));
                    }
                }

                string xml = string.Format(
                    "<toast activationType=\"protocol\" launch=\"pcmon://act/{0}\"{1}>" +
                    "<visual><binding template=\"ToastGeneric\">" +
                    "<text>{2}</text>" +
                    "<text>{3}</text>" +
                    "<text>{4}</text>" +
                    "</binding></visual>" +
                    "<actions>{5}</actions></toast>",
                    XmlEscape(tOpen),
                    scenarioAttr,
                    XmlEscape(alert.Title),
                    XmlEscape(alert.Line1),
                    XmlEscape(alert.Line2),
                    actionsXml.ToString());

                ShowRawToastXml(xml, alert.ToastTag, false, 0);
            }
            catch (Exception ex)
            {
                LogError("ShowAlertToast", ex);
            }
        }

        private static void ShowSilentReceiptToast(string tag, string title, string message)
        {
            try
            {
                string xml = string.Format(
                    "<toast>" +
                    "<visual><binding template=\"ToastGeneric\">" +
                    "<text>{0}</text>" +
                    "<text>{1}</text>" +
                    "</binding></visual>" +
                    "<audio silent=\"true\"/>" +
                    "</toast>",
                    XmlEscape(title),
                    XmlEscape(message));
                ShowRawToastXml(xml, string.IsNullOrEmpty(tag) ? "pcmon-receipt" : tag, true, 6);
            }
            catch (Exception ex)
            {
                LogError("ReceiptToast", ex);
            }
        }

        private static void ShowRawToastXml(string xml, string tag, bool autoExpire, int expireSec)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            ToastNotification toast = new ToastNotification(doc);
            toast.Group = "pcmon";
            toast.Tag = string.IsNullOrEmpty(tag) ? "pcmon-main" : tag;
            if (autoExpire && expireSec > 0)
                toast.ExpirationTime = DateTimeOffset.Now.AddSeconds(expireSec);

            try
            {
                ToastNotificationManager.CreateToastNotifier(Config.ToastAppId).Show(toast);
            }
            catch
            {
                // Fallback to Windows PowerShell built-in AUMID
                ToastNotificationManager.CreateToastNotifier(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe").Show(toast);
            }
        }

        private static int HandleProtocolUri(string uri)
        {
            // Expected format: pcmon://act/<24hexTicket>, pcmon://open, pcmon://now, pcmon://mute/1h, pcmon://mute/off
            if (string.IsNullOrEmpty(uri)) return 1;
            string trimmed = uri.Trim().Trim('"').TrimEnd('/');
            if (trimmed.StartsWith("pcmon://open", StringComparison.OrdinalIgnoreCase))
            {
                OpenDashboard();
                return 0;
            }
            if (trimmed.StartsWith("pcmon://now", StringComparison.OrdinalIgnoreCase))
            {
                SignalDaemonSample();
                ShowSilentReceiptToast("pcmon-receipt", "🔄 已触发即时采样", "最新系统快照已写入，刷新看板页面即可查看。");
                return 0;
            }
            if (trimmed.StartsWith("pcmon://mute/", StringComparison.OrdinalIgnoreCase))
            {
                string durArg = trimmed.Substring("pcmon://mute/".Length);
                HandleMute(durArg);
                string tip = (durArg == "off" || durArg == "0")
                    ? "已恢复常规分级提醒。"
                    : string.Format(CultureInfo.InvariantCulture, "已开启免打扰 ({0})，仅保留 ≥{1:0.#}% 紧急救命告警。", durArg, Config.Thresholds.CommitCriticalPct);
                ShowSilentReceiptToast("pcmon-receipt", "🔕 免打扰状态已更新", tip);
                SignalDaemonSample();
                return 0;
            }
            if (trimmed.StartsWith("pcmon://disk-scan", StringComparison.OrdinalIgnoreCase))
            {
                DiskScanReport rep = RunDiskSuggestionScan();
                SignalDaemonSample();
                ShowSilentReceiptToast("pcmon-disk", "🔍 " + SystemDriveLabel + "扫描已刷新",
                    string.Format(CultureInfo.InvariantCulture, "发现 {0} 项可安全清理建议，合计 {1:0.0} GB。", rep.Items.Count, rep.TotalReclaimGb));
                return 0;
            }

            Match m = Regex.Match(trimmed, @"pcmon://act/(?<tk>[a-fA-F0-9]{16,40})");
            if (!m.Success) return 1;

            string tk = m.Groups["tk"].Value.ToLowerInvariant();
            string tkPath = Path.Combine(TicketsDir, tk + ".json");
            if (!File.Exists(tkPath))
            {
                ShowSilentReceiptToast("pcmon-receipt", "ℹ️ 票据已失效", "该操作已执行或已过期，请查看看板最新状态。");
                return 0;
            }

            TicketRecord rec = LoadJsonOrDefault<TicketRecord>(tkPath, null);
            try { File.Delete(tkPath); } catch { } // One-time consume!

            if (rec == null || ToUnixSeconds(DateTime.UtcNow) > rec.ExpiresUnix)
            {
                ShowSilentReceiptToast("pcmon-receipt", "ℹ️ 票据已过期", "单据超过有效期，未执行任何高危改动。");
                return 0;
            }

            if (rec.OptionCode == "OPEN")
            {
                OpenDashboard();
                return 0;
            }

            string feedback = ExecuteAlertOption(rec.AlertId, rec.OptionCode, "desktop");
            AlertRecord alert = FindAlert(rec.AlertId);
            string tag = alert != null ? alert.ToastTag : "pcmon-receipt";
            ShowSilentReceiptToast(tag, "✅ 本机管家已处理", feedback);
            return 0;
        }

        private static int HandleCliAct(string codeOrId, string maybeCode)
        {
            string alertId = null;
            string optCode = codeOrId.Trim();
            if (!optCode.StartsWith("#") && !string.IsNullOrEmpty(maybeCode))
            {
                alertId = optCode;
                optCode = maybeCode.Trim();
            }
            if (!optCode.StartsWith("#")) optCode = "#" + optCode;

            if (string.IsNullOrEmpty(alertId))
            {
                var pending = LoadPendingAlerts().Where(a => a.Status == "pending").OrderByDescending(a => a.CreatedUnix).FirstOrDefault();
                if (pending == null)
                {
                    WriteCliResult("当前没有待处理的告警单（可能已在桌面端闭环或水位已恢复）。");
                    return 0;
                }
                alertId = pending.Id;
            }

            string msg = ExecuteAlertOption(alertId, optCode, "feishu_or_cli");
            WriteCliResult(msg);
            return 0;
        }

        private static string ExecuteAlertOption(string alertId, string optionCode, string source)
        {
            List<AlertRecord> list = LoadPendingAlerts();
            AlertRecord alert = list.FirstOrDefault(a => string.Equals(a.Id, alertId, StringComparison.OrdinalIgnoreCase));
            if (alert == null)
                return "未找到对应告警单 " + alertId + "。";

            if (alert.Status != "pending")
                return string.Format("告警单 {0} 状态为 [{1}]（{2}），无需重复执行。", alert.Id, alert.Status, alert.ResolutionNote ?? "已闭环");

            if (!HasOrcaIntegration && string.Equals(optionCode, "#2", StringComparison.OrdinalIgnoreCase))
                return "当前为独立运行模式，未启用 #2 AI 深度诊断（可用 #1 执行处理或 #3 忽略 30 分钟）。";

            AlertOption opt = alert.Options != null
                ? alert.Options.FirstOrDefault(o => string.Equals(o.Code, optionCode, StringComparison.OrdinalIgnoreCase))
                : null;
            if (opt == null)
                return "未找到选项 " + optionCode + "。";

            DateTime nowLocal = DateTime.Now;
            string resultMsg;

            if (opt.ActionType == "ignore")
            {
                alert.Status = "ignored";
                alert.ResolutionNote = "已手动忽略 30 分钟";
                SaveJson(Path.Combine(StateDir, "pending-alerts.json"), list);
                AppendEvent(nowLocal, "info", "手动忽略告警", alert.Title + "（冷却 30 分钟，恶化至紧急线自动破冰）");
                return "已忽略 30 分钟（若水位恶化至紧急线仍会自动破冰提醒）。";
            }

            if (opt.ActionType == "ai_diagnose")
            {
                if (!HasOrcaIntegration)
                    return "当前为独立运行模式，未配置 AI 深度诊断通道。";
                TriggerOnDemandAiDiagnosis(alert);
                return string.Format("已生成 ≤300 Token 脱敏微快照并唤醒 {0} 深度分析，结果将推送到飞书/看板。", Config.BotName);
            }

            // Re-read live Commit/Disk before destructive action (Triple Idempotent Guard #3: Live Watermark Check)
            Native.PERFORMANCE_INFORMATION perf;
            perf.cb = (uint)Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION));
            Native.GetPerformanceInfo(out perf, perf.cb);
            ulong pageSize = perf.PageSize.ToUInt64();
            double beforeCommitGb = Math.Round((perf.CommitTotal.ToUInt64() * pageSize) / 1073741824.0, 2);
            double commitLimitGb = Math.Round((perf.CommitLimit.ToUInt64() * pageSize) / 1073741824.0, 2);
            double liveCommitPct = commitLimitGb > 0 ? Math.Round(beforeCommitGb * 100.0 / commitLimitGb, 1) : 0;

            if (alert.Category == "commit" && liveCommitPct < Config.Thresholds.CommitRecoverPct)
            {
                alert.Status = "resolved";
                alert.ResolutionNote = "执行前水位已自然回落至安全区";
                SaveJson(Path.Combine(StateDir, "pending-alerts.json"), list);
                return string.Format(CultureInfo.InvariantCulture, "当前 Commit 已自然回落至 {0:0.#}%，自动取消杀进程以保护现场。", liveCommitPct);
            }

            if (opt.ActionType == "kill_proc")
            {
                // Triple Idempotent Guard #2: PID + CreateTime exact match
                int dummy;
                List<ProcSnap> curProcs = QueryAllProcesses(0.1, out dummy);
                ProcSnap liveTarget = curProcs.FirstOrDefault(p => p.Pid == opt.TargetPid);
                if (liveTarget == null || Math.Abs(liveTarget.CreateTime - opt.TargetCreateTime) > 10000000L)
                {
                    alert.Status = "resolved";
                    alert.ResolutionNote = "目标进程已自行退出（拦截 PID 复用误杀）";
                    SaveJson(Path.Combine(StateDir, "pending-alerts.json"), list);
                    return string.Format("目标进程 {0} (PID {1}) 已退出，已自动拦截防复用误杀。", opt.TargetName, opt.TargetPid);
                }

                try
                {
                    using (Process p = Process.GetProcessById(opt.TargetPid))
                    {
                        p.Kill();
                        p.WaitForExit(1500);
                    }
                    Thread.Sleep(250);
                    Native.GetPerformanceInfo(out perf, perf.cb);
                    double afterCommitGb = Math.Round((perf.CommitTotal.ToUInt64() * pageSize) / 1073741824.0, 2);
                    double afterPct = commitLimitGb > 0 ? Math.Round(afterCommitGb * 100.0 / commitLimitGb, 1) : 0;
                    double freed = Math.Max(0, Math.Round(beforeCommitGb - afterCommitGb, 2));
                    resultMsg = string.Format(CultureInfo.InvariantCulture, "已结束 {0}，释放 {1:0.00} GB，Commit 回落至 {2:0.#}%。", opt.TargetName, freed, afterPct);
                }
                catch (Exception ex)
                {
                    return "结束进程失败：" + ex.Message;
                }
            }
            else if (opt.ActionType == "throttle_proc")
            {
                int dummy;
                List<ProcSnap> curProcs = QueryAllProcesses(0.1, out dummy);
                ProcSnap liveTarget = curProcs.FirstOrDefault(p => p.Pid == opt.TargetPid);
                if (liveTarget == null || Math.Abs(liveTarget.CreateTime - opt.TargetCreateTime) > 10000000L)
                {
                    resultMsg = "目标进程已退出，无需限流。";
                }
                else
                {
                    Native.SetEcoQoS(opt.TargetPid, opt.TargetCreateTime, true);
                    Native.SetLowMemoryPriority(opt.TargetPid, true);
                    resultMsg = string.Format(
                        HasHybridCores
                            ? "已将 {0} 导流至能效核并标记低内存优先级。"
                            : "已对 {0} 开启 EcoQoS 效能模式限流并标记低内存优先级。",
                        opt.TargetName);
                }
            }
            else if (opt.ActionType == "clean_temp")
            {
                double freedGb = ExecuteSafeTempCleanup();
                resultMsg = string.Format(CultureInfo.InvariantCulture, "已安全清理超 7 天无锁纯临时子项，释放 {0:0.00} GB。", freedGb);
            }
            else
            {
                resultMsg = "未知操作类型。";
            }

            alert.Status = "resolved";
            alert.ResolutionNote = resultMsg;
            SaveJson(Path.Combine(StateDir, "pending-alerts.json"), list);
            AppendEvent(nowLocal, "action", "已执行确认处置 (" + source + ")", resultMsg);

            if (source == "desktop" && alert.FeishuSent && HasOrcaIntegration)
            {
                PostToOwnerFeishu(string.Format("✅ 告警单 [{0}] 已在桌面端闭环：{1}", alert.Id, resultMsg));
            }
            SignalDaemonSample();
            return resultMsg;
        }

        private static readonly object CleanLock = new object();
        private static readonly object CleanJobLock = new object();
        private static readonly object DiskFileLock = new object();
        private static readonly object TuneLock = new object();
        private static DiskCleanJobState CurrentCleanJob = new DiskCleanJobState();

        private static int ReadActivePort()
        {
            if (ActiveUiPort >= 1024 && ActiveUiPort <= 65535)
                return ActiveUiPort;
            try
            {
                string portFile = Path.Combine(StateDir, "port.txt");
                if (File.Exists(portFile))
                {
                    int parsed;
                    if (int.TryParse(File.ReadAllText(portFile, Encoding.ASCII).Trim(), out parsed) && parsed >= 1024 && parsed <= 65535)
                        return parsed;
                }
            }
            catch { }
            return (Config != null && Config.Port >= 1024 && Config.Port <= 65500) ? Config.Port : DefaultUiPort;
        }

        private static void WriteActivePortFile(int port)
        {
            try
            {
                File.WriteAllText(Path.Combine(StateDir, "port.txt"), port.ToString(CultureInfo.InvariantCulture), Encoding.ASCII);
            }
            catch (Exception ex)
            {
                LogError("WriteActivePort", ex);
            }
        }

        private static TcpListener StartLocalUiServer(EventWaitHandle wakeEvt)
        {
            string portFile = Path.Combine(StateDir, "port.txt");
            try { if (File.Exists(portFile)) File.Delete(portFile); } catch { }

            int basePort = (Config != null && Config.Port >= 1024 && Config.Port <= 65500) ? Config.Port : DefaultUiPort;
            TcpListener listener = null;
            int boundPort = basePort;

            for (int offset = 0; offset <= 10; offset++)
            {
                int candidate = basePort + offset;
                TcpListener attempt = new TcpListener(IPAddress.Loopback, candidate);
                try
                {
                    attempt.Start();
                    listener = attempt;
                    boundPort = candidate;
                    break;
                }
                catch (SocketException)
                {
                    try { attempt.Stop(); } catch { }
                }
            }

            if (listener == null)
            {
                LogError("LocalUiServer", new InvalidOperationException("No free loopback port in " + basePort + ".." + (basePort + 10)));
                return null;
            }

            ActiveUiPort = boundPort;
            WriteActivePortFile(boundPort);

            Thread srvThread = new Thread(() =>
            {
                try
                {
                    while (!DaemonStopRequested)
                    {
                        TcpClient client = listener.AcceptTcpClient();
                        ThreadPool.QueueUserWorkItem(_ => HandleHttpClient(client, wakeEvt));
                    }
                }
                catch (SocketException)
                {
                    if (!DaemonStopRequested) LogError("LocalUiServer", new InvalidOperationException("Listener socket closed unexpectedly."));
                }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    if (!DaemonStopRequested) LogError("LocalUiServer", ex);
                }
                finally
                {
                    try { listener.Stop(); } catch { }
                }
            });
            srvThread.IsBackground = true;
            srvThread.Start();
            return listener;
        }

        private static void HandleHttpClient(TcpClient client, EventWaitHandle wakeEvt)
        {
            try
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 30000;
                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    try
                    {
                        const int maxHeaderBytes = 16384;
                        const int maxBodyBytes = 262144;
                        byte[] chunk = new byte[4096];
                        int headerEndIdx = -1;
                        byte[] rawBytes;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            while (headerEndIdx < 0)
                            {
                                int n = ns.Read(chunk, 0, chunk.Length);
                                if (n <= 0) break;
                                ms.Write(chunk, 0, n);
                                rawBytes = ms.ToArray();
                                headerEndIdx = FindHeaderTerminator(rawBytes);
                                if (headerEndIdx < 0 && rawBytes.Length > maxHeaderBytes)
                                {
                                    WriteHttpResponse(ns, "431 Request Header Fields Too Large", "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"header_too_large\"}");
                                    return;
                                }
                            }
                            rawBytes = ms.ToArray();
                        }
                        if (rawBytes.Length == 0 || headerEndIdx < 0) return;

                        string headPart = Encoding.UTF8.GetString(rawBytes, 0, headerEndIdx);
                        int bodyStart = headerEndIdx + 4;
                        int initialBodyBytes = rawBytes.Length - bodyStart;

                        string[] lines = headPart.Split(new[] { "\r\n" }, StringSplitOptions.None);
                        if (lines.Length == 0) return;
                        string[] first = lines[0].Split(' ');
                        if (first.Length < 2) return;
                        string method = first[0].ToUpperInvariant();
                        string rawPath = first[1];
                        int qIdx = rawPath.IndexOf('?');
                        string path = (qIdx >= 0 ? rawPath.Substring(0, qIdx) : rawPath).ToLowerInvariant();

                        string hostHeader = "";
                        string origin = "";
                        string secFetchSite = "";
                        string tokenHeader = "";
                        int contentLen = 0;
                        for (int i = 1; i < lines.Length; i++)
                        {
                            int colon = lines[i].IndexOf(':');
                            if (colon <= 0) continue;
                            string hk = lines[i].Substring(0, colon).Trim().ToLowerInvariant();
                            string hv = lines[i].Substring(colon + 1).Trim();
                            if (hk == "host") hostHeader = hv;
                            else if (hk == "origin") origin = hv;
                            else if (hk == "sec-fetch-site") secFetchSite = hv;
                            else if (hk == "x-pcmon-token") tokenHeader = hv;
                            else if (hk == "content-length") int.TryParse(hv, out contentLen);
                        }

                        if (!IsAllowedLoopbackHost(hostHeader))
                        {
                            WriteHttpResponse(ns, "403 Forbidden", "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"host_forbidden\"}");
                            return;
                        }

                        if (string.Equals(secFetchSite, "cross-site", StringComparison.OrdinalIgnoreCase))
                        {
                            WriteHttpResponse(ns, "403 Forbidden", "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"cross_site_forbidden\"}");
                            return;
                        }

                        int activePort = ReadActivePort();
                        string allowedLoopbackOrigin = "http://127.0.0.1:" + activePort;
                        string allowedLocalhostOrigin = "http://localhost:" + activePort;
                        if (!string.IsNullOrEmpty(origin)
                            && !string.Equals(origin, allowedLoopbackOrigin, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(origin, allowedLocalhostOrigin, StringComparison.OrdinalIgnoreCase))
                        {
                            WriteHttpResponse(ns, "403 Forbidden", "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"origin_forbidden\"}");
                            return;
                        }

                        string bodyPart = "";
                        if (contentLen > maxBodyBytes)
                        {
                            WriteHttpResponse(ns, "413 Payload Too Large", "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"payload_too_large\"}");
                            return;
                        }
                        if (contentLen > 0 || initialBodyBytes > 0)
                        {
                            using (MemoryStream bodyMs = new MemoryStream())
                            {
                                if (initialBodyBytes > 0)
                                    bodyMs.Write(rawBytes, bodyStart, initialBodyBytes);
                                while (bodyMs.Length < contentLen)
                                {
                                    int remaining = (int)Math.Min(chunk.Length, contentLen - bodyMs.Length);
                                    int more = ns.Read(chunk, 0, remaining);
                                    if (more <= 0) break;
                                    bodyMs.Write(chunk, 0, more);
                                }
                                bodyPart = Encoding.UTF8.GetString(bodyMs.ToArray());
                            }
                        }

                        if (method == "GET")
                        {
                            if (path == "/" || path == "/dashboard.html")
                            {
                                ServeStaticFile(ns, Path.Combine(RootDir, "dashboard.html"), "text/html; charset=utf-8");
                                return;
                            }
                            if (path == "/state/latest-status.js")
                            {
                                ServeStaticFile(ns, Path.Combine(StateDir, "latest-status.js"), "application/javascript; charset=utf-8");
                                return;
                            }
                            if (path == "/state/disk-suggestions.js")
                            {
                                MaybeRefreshDiskSuggestions(6.0);
                                byte[] diskJsBytes;
                                lock (DiskFileLock)
                                {
                                    string diskJsPath = Path.Combine(StateDir, "disk-suggestions.js");
                                    diskJsBytes = File.Exists(diskJsPath)
                                        ? File.ReadAllBytes(diskJsPath)
                                        : Encoding.UTF8.GetBytes("window.PCMON_DISK=null;\r\n");
                                }
                                WriteHttpBytes(ns, "200 OK", "application/javascript; charset=utf-8", diskJsBytes);
                                return;
                            }
                            if (path == "/data/samples-prev.js")
                            {
                                ServeStaticFile(ns, Path.Combine(DataDir, "samples-prev.js"), "application/javascript; charset=utf-8");
                                return;
                            }
                            if (path == "/data/samples-curr.js")
                            {
                                ServeStaticFile(ns, Path.Combine(DataDir, "samples-curr.js"), "application/javascript; charset=utf-8");
                                return;
                            }
                            if (path == "/data/events-curr.js")
                            {
                                ServeStaticFile(ns, Path.Combine(DataDir, "events-curr.js"), "application/javascript; charset=utf-8");
                                return;
                            }
                            if (path == "/api/ping")
                            {
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8", "{\"ok\":true}");
                                return;
                            }
                            if (path == "/api/bootstrap")
                            {
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(new { ok = true, token = SessionWriteToken, port = ReadActivePort() }));
                                return;
                            }
                            if (path == "/api/disk-clean-status")
                            {
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(BuildCleanJobStatusPayload(CurrentCleanJob)));
                                return;
                            }
                            if (path == "/api/tune-state")
                            {
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(ReadTuneStatePayload()));
                                return;
                            }
                            if (path == "/api/vram-scan")
                            {
                                object vramPayload = ScanVramProcesses();
                                Native.TrimOwnMemory();
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(vramPayload));
                                return;
                            }
                        }

                        if (method == "POST")
                        {
                            if (!ValidateSessionToken(tokenHeader))
                            {
                                WriteHttpResponse(ns, "403 Forbidden", "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"invalid_token\"}");
                                return;
                            }

                            if (path == "/api/now")
                            {
                                ExecuteSampleCycle(false);
                                Native.TrimOwnMemory();
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(new { ok = true, status = LastStatusSnapshot }));
                                return;
                            }
                            if (path == "/api/mute")
                            {
                                string dur = string.IsNullOrEmpty(bodyPart) ? "1h" : bodyPart.Trim();
                                HandleMute(dur);
                                ExecuteSampleCycle(false);
                                Native.TrimOwnMemory();
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8", "{\"ok\":true}");
                                return;
                            }
                            if (path == "/api/disk-scan")
                            {
                                DiskScanReport rep = RunDiskSuggestionScan();
                                ExecuteSampleCycle(false);
                                Native.TrimOwnMemory();
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(new { ok = true, disk = rep }));
                                return;
                            }
                            if (path == "/api/disk-open")
                            {
                                OpenDiskItemFolder(bodyPart.Trim());
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8", "{\"ok\":true}");
                                return;
                            }
                            if (path == "/api/tune-apply")
                            {
                                string tuneStatus;
                                string tuneJson = HandleTuneApplyRequest(bodyPart, out tuneStatus);
                                Native.TrimOwnMemory();
                                WriteHttpResponse(ns, tuneStatus, "application/json; charset=utf-8", tuneJson);
                                return;
                            }
                            if (path == "/api/open-graphics-settings")
                            {
                                OpenGraphicsSettings();
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8", "{\"ok\":true}");
                                return;
                            }
                            if (path == "/api/vram-reclaim")
                            {
                                string reclaimStatus;
                                string reclaimJson = HandleVramReclaimRequest(bodyPart, out reclaimStatus);
                                Native.TrimOwnMemory();
                                WriteHttpResponse(ns, reclaimStatus, "application/json; charset=utf-8", reclaimJson);
                                return;
                            }
                            if (path == "/api/disk-clean")
                            {
                                string[] ids = (bodyPart ?? "").Split(new[] { ',', ';', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                                List<string> selected = ParseValidDiskCleanIds(ids);
                                if (selected.Count == 0)
                                {
                                    DiskScanReport currentRep = RunDiskSuggestionScan();
                                    WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                        Json.Serialize(new
                                        {
                                            ok = true,
                                            async = false,
                                            freedGb = 0.0,
                                            cFreeGb = currentRep.CDriveFreeGb,
                                            deletedFiles = 0,
                                            skippedCount = 0,
                                            deletedGb = 0.0,
                                            disk = currentRep
                                        }));
                                    return;
                                }

                                DiskCleanJobState job;
                                bool alreadyRunning;
                                object statusSnapshot = StartOrReuseDiskCleanJob(selected, out job, out alreadyRunning);
                                WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8",
                                    Json.Serialize(new
                                    {
                                        ok = true,
                                        async = true,
                                        alreadyRunning = alreadyRunning,
                                        jobId = job.JobId,
                                        status = statusSnapshot
                                    }));
                                return;
                            }
                        }

                        WriteHttpResponse(ns, "404 Not Found", "text/plain; charset=utf-8", "Not Found");
                    }
                    catch (Exception ex)
                    {
                        LogError("HandleHttpClient", ex);
                        try
                        {
                            if (ns.CanWrite)
                            {
                                WriteHttpResponse(ns, "500 Internal Server Error", "application/json; charset=utf-8",
                                    "{\"ok\":false,\"error\":\"internal_error\"}");
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("HandleHttpClient", ex);
            }
        }

        private static int FindHeaderTerminator(byte[] data)
        {
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                    return i;
            }
            return -1;
        }

        private static bool IsAllowedLoopbackHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            string h = host.Trim();
            int activePort = ReadActivePort();
            return string.Equals(h, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(h, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(h, "127.0.0.1:" + activePort, StringComparison.OrdinalIgnoreCase)
                || string.Equals(h, "localhost:" + activePort, StringComparison.OrdinalIgnoreCase);
        }

        private static void ServeStaticFile(NetworkStream ns, string filePath, string contentType)
        {
            if (!File.Exists(filePath))
            {
                WriteHttpResponse(ns, "200 OK", contentType, "");
                return;
            }
            byte[] bytes = File.ReadAllBytes(filePath);
            WriteHttpBytes(ns, "200 OK", contentType, bytes);
        }

        private static void WriteHttpResponse(NetworkStream ns, string status, string contentType, string body)
        {
            WriteHttpBytes(ns, status, contentType, Encoding.UTF8.GetBytes(body ?? ""));
        }

        private static void WriteHttpBytes(NetworkStream ns, string status, string contentType, byte[] body)
        {
            string header = string.Format(
                "HTTP/1.1 {0}\r\nContent-Type: {1}\r\nContent-Length: {2}\r\nCache-Control: no-store, no-cache, must-revalidate\r\nConnection: close\r\n\r\n",
                status, contentType, body.Length);
            byte[] hBytes = Encoding.ASCII.GetBytes(header);
            ns.Write(hBytes, 0, hBytes.Length);
            if (body.Length > 0) ns.Write(body, 0, body.Length);
            ns.Flush();
        }

        private const string RegPersonalizePath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string RegExplorerAdvancedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private const string RegGameBarPath = @"Software\Microsoft\GameBar";
        private const string RegDirectXUserGpuPrefsPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
        private const string RegGraphicsDriversPath = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
        private const string SubGroupPciExpress = "501a4d13-42af-4429-9fd1-a8218c268e20";
        private const string SettingPcieAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";
        private static readonly Regex PowerPlanLineRx = new Regex(
            @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\((.+)\)\s*(\*)?\s*$",
            RegexOptions.Compiled);
        private static readonly Regex StrictGuidRx = new Regex(
            @"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
            RegexOptions.Compiled);
        private static readonly Regex AcPowerIndexRx = new Regex(
            @"(?:Current AC Power Setting Index|当前交流电源设置索引)\s*:\s*0x([0-9a-fA-F]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex HexPowerIndexLineRx = new Regex(
            @":\s*0x([0-9a-fA-F]{8})\s*$",
            RegexOptions.Compiled);
        private static readonly Regex WddmPidRx = new Regex(
            @"^pid_(\d+)_",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex GpuProcessArgRx = new Regex(
            @"(?:^|[\s""])--type=gpu-process(?:$|[\s""])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> VramShellHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "powershell", "pwsh", "cmd", "conhost", "openconsole", "windowsterminal",
            "pcmonagent", "wscript", "cscript", "bash", "sh"
        };

        private static readonly HashSet<string> VramRemoteAncestors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "gameviewerserver", "gameviewer", "sunloginclient", "todesk", "todesk_service",
            "anydesk", "teamviewer", "rustdesk", "mstsc", "rdpclip"
        };

        private static readonly HashSet<string> VramSystemAndRemote = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "system", "idle", "registry", "smss", "csrss", "wininit", "services", "lsass",
            "svchost", "fontdrvhost", "winlogon", "dwm", "explorer", "sihost", "taskhostw",
            "searchhost", "startmenuexperiencehost", "shellexperiencehost", "shellhost",
            "applicationframehost", "textinputhost", "lockapp", "ctfmon", "audiodg",
            "spoolsv", "msmpeng", "nissrv", "securityhealthservice",
            "gameviewerserver", "gameviewer", "sunloginclient", "todesk", "todesk_service",
            "anydesk", "teamviewer", "rustdesk", "mstsc", "rdpclip"
        };

        private static readonly HashSet<string> ProcessTreeStopLaunchers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "services", "svchost", "wininit", "winlogon", "userinit", "sihost",
            "taskhostw", "runtimebroker", "system", "idle", "csrss", "smss",
            "cmd", "powershell", "pwsh", "conhost", "openconsole", "windowsterminal"
        };

        private static readonly Dictionary<string, string> VramFriendlyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "chrome", "Chrome" },
            { "msedge", "Edge" },
            { "firefox", "Firefox" },
            { "feishu", "飞书" },
            { "lark", "飞书" },
            { "weixin", "微信" },
            { "wechat", "微信" },
            { "wechatappex", "微信小程序" },
            { "wxwork", "企业微信" },
            { "dingtalk", "钉钉" },
            { "wemeetapp", "腾讯会议" },
            { "orca", "Orca" },
            { "code", "VS Code" },
            { "cursor", "Cursor" },
            { "windsurf", "Windsurf" },
            { "devenv", "Visual Studio" },
            { "rider64", "Rider" },
            { "idea64", "IntelliJ IDEA" },
            { "pycharm64", "PyCharm" },
            { "webstorm64", "WebStorm" },
            { "goland64", "GoLand" },
            { "clion64", "CLion" },
            { "dwm", "桌面窗口管理器" },
            { "explorer", "Windows 资源管理器" },
            { "gameviewerserver", "远控服务 (GameViewer)" },
            { "sunloginclient", "向日葵远控" },
            { "todesk", "ToDesk 远控" },
            { "docker", "Docker" },
            { "com.docker.backend", "Docker Desktop" },
            { "vmmem", "WSL / Hyper-V 虚拟机" },
            { "vmmemwsl", "WSL 虚拟机" },
            { "ollama", "Ollama 大模型" },
            { "python", "Python" },
            { "java", "Java" },
            { "go", "Go" }
        };

        private static int GetOsBuildNumber()
        {
            // Manifest-less .NET 4.x exes receive a spoofed Win8 build from Environment.OSVersion; RtlGetVersion returns the real build.
            try
            {
                Native.OSVERSIONINFOEXW osv = new Native.OSVERSIONINFOEXW();
                osv.dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(Native.OSVERSIONINFOEXW));
                if (Native.RtlGetVersion(ref osv) == 0 && osv.dwBuildNumber > 0)
                    return (int)osv.dwBuildNumber;
            }
            catch { }
            return Environment.OSVersion.Version.Build;
        }

        private static bool IsWin11OrLater()
        {
            return GetOsBuildNumber() >= 22000;
        }

        private static bool TryQueryPcieAspmAcIndex(out int acIndex)
        {
            acIndex = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powercfg.exe",
                    Arguments = string.Format("/query SCHEME_CURRENT {0} {1}", SubGroupPciExpress, SettingPcieAspm),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.Default,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    if (p.ExitCode != 0 || string.IsNullOrEmpty(output)) return false;

                    Match m = AcPowerIndexRx.Match(output);
                    if (m.Success)
                    {
                        acIndex = Convert.ToInt32(m.Groups[1].Value, 16);
                        return true;
                    }

                    List<int> hexVals = new List<int>();
                    foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        Match hm = HexPowerIndexLineRx.Match(line);
                        if (hm.Success)
                            hexVals.Add(Convert.ToInt32(hm.Groups[1].Value, 16));
                    }
                    if (hexVals.Count >= 2)
                    {
                        acIndex = hexVals[0];
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("TryQueryPcieAspmAcIndex", ex);
            }
            return false;
        }

        private static bool IsValidPowerSchemeArg(string schemeArg)
        {
            return string.Equals(schemeArg, "SCHEME_CURRENT", StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(schemeArg) && StrictGuidRx.IsMatch(schemeArg.Trim()));
        }

        private static bool TrySetPcieAspmAcIndex(int acIndex)
        {
            return TrySetPcieAspmAcIndex("SCHEME_CURRENT", acIndex);
        }

        private static bool TrySetPcieAspmAcIndex(string schemeArg, int acIndex)
        {
            if (acIndex < 0 || acIndex > 2 || !IsValidPowerSchemeArg(schemeArg)) return false;
            string safeScheme = schemeArg.Trim();
            try
            {
                ProcessStartInfo setPsi = new ProcessStartInfo
                {
                    FileName = "powercfg.exe",
                    Arguments = string.Format("/setacvalueindex {0} {1} {2} {3}", safeScheme, SubGroupPciExpress, SettingPcieAspm, acIndex),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(setPsi))
                {
                    if (p == null) return false;
                    p.WaitForExit(5000);
                    if (p.ExitCode != 0) return false;
                }

                ProcessStartInfo actPsi = new ProcessStartInfo
                {
                    FileName = "powercfg.exe",
                    Arguments = "/setactive SCHEME_CURRENT",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(actPsi))
                {
                    if (p == null) return false;
                    p.WaitForExit(5000);
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                LogError("TrySetPcieAspmAcIndex", ex);
                return false;
            }
        }

        private static string ReadDirectXUserGlobalSettings(out RegReadStatus status)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegDirectXUserGpuPrefsPath, false))
                {
                    if (key == null)
                    {
                        status = RegReadStatus.Missing;
                        return null;
                    }
                    object val = key.GetValue("DirectXUserGlobalSettings", null);
                    if (val == null)
                    {
                        status = RegReadStatus.Missing;
                        return null;
                    }
                    status = RegReadStatus.Present;
                    return Convert.ToString(val, CultureInfo.InvariantCulture) ?? "";
                }
            }
            catch (Exception ex)
            {
                LogError("ReadDirectXUserGlobalSettings", ex);
                status = RegReadStatus.Error;
                return null;
            }
        }

        private static bool TryExtractSwapEffectUpgradeValue(string raw, out string val)
        {
            val = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] parts = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim();
                if (string.Equals(k, "SwapEffectUpgradeEnable", StringComparison.OrdinalIgnoreCase))
                {
                    val = part.Substring(eq + 1).Trim();
                    return true;
                }
            }
            return false;
        }

        private static bool IsSwapEffectUpgradeEnabled(string raw)
        {
            string val;
            return TryExtractSwapEffectUpgradeValue(raw, out val)
                && string.Equals(val, "1", StringComparison.Ordinal);
        }

        private static string MutateSwapEffectUpgradeSetting(string raw, string targetValueOrNull)
        {
            List<string> pairs = new List<string>();
            bool updated = false;
            string targetPair = targetValueOrNull != null ? ("SwapEffectUpgradeEnable=" + targetValueOrNull) : null;

            if (!string.IsNullOrWhiteSpace(raw))
            {
                string[] parts = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string part in parts)
                {
                    string trimmed = part.Trim();
                    if (trimmed.Length == 0) continue;
                    int eq = trimmed.IndexOf('=');
                    if (eq > 0 && string.Equals(trimmed.Substring(0, eq).Trim(), "SwapEffectUpgradeEnable", StringComparison.OrdinalIgnoreCase))
                    {
                        if (targetPair != null && !updated)
                        {
                            pairs.Add(targetPair);
                            updated = true;
                        }
                        continue;
                    }
                    pairs.Add(trimmed);
                }
            }
            if (targetPair != null && !updated)
                pairs.Add(targetPair);

            return pairs.Count > 0 ? (string.Join(";", pairs) + ";") : "";
        }

        private static bool WriteWindowedSwapUpgrade(bool enable)
        {
            RegReadStatus status;
            string current = ReadDirectXUserGlobalSettings(out status);
            if (status == RegReadStatus.Error) return false;
            string updated = MutateSwapEffectUpgradeSetting(current, enable ? "1" : "0");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegDirectXUserGpuPrefsPath))
            {
                if (key == null) return false;
                key.SetValue("DirectXUserGlobalSettings", updated, RegistryValueKind.String);
                return true;
            }
        }

        private static void RestoreSwapEffectUpgradeSetting(
            bool? hadWholeRegValue,
            bool? hadSwapKey,
            string originalSwapValue,
            string legacyRawValue)
        {
            RegReadStatus liveStatus;
            string liveRaw = ReadDirectXUserGlobalSettings(out liveStatus);
            if (liveStatus == RegReadStatus.Error) return;

            bool restoreKey;
            string restoreVal = null;
            if (hadSwapKey.HasValue)
            {
                restoreKey = hadSwapKey.Value;
                restoreVal = originalSwapValue;
            }
            else
            {
                restoreKey = TryExtractSwapEffectUpgradeValue(legacyRawValue, out restoreVal);
            }

            string mutated = MutateSwapEffectUpgradeSetting(liveRaw, restoreKey ? (restoreVal ?? "0") : null);
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegDirectXUserGpuPrefsPath))
            {
                if (key == null) return;
                if (mutated.Length == 0 && hadWholeRegValue == false)
                {
                    if (key.GetValue("DirectXUserGlobalSettings", null) != null)
                        key.DeleteValue("DirectXUserGlobalSettings", false);
                }
                else
                {
                    key.SetValue("DirectXUserGlobalSettings", mutated, RegistryValueKind.String);
                }
            }
        }

        private static void QueryHagsStatus(out bool supported, out bool enabled, out string source, out string label)
        {
            if (Native.TryQueryHagsCaps(out supported, out enabled))
            {
                source = "WDDM";
                label = !supported ? "驱动不支持" : (enabled ? "已开启" : "未开启");
                return;
            }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(RegGraphicsDriversPath, false))
                {
                    object val = key != null ? key.GetValue("HwSchMode", null) : null;
                    if (val != null)
                    {
                        int mode = Convert.ToInt32(val, CultureInfo.InvariantCulture);
                        supported = true;
                        enabled = (mode == 2);
                        source = "Registry";
                        label = enabled ? "已开启" : "未开启";
                        return;
                    }
                }
            }
            catch { }

            supported = false;
            enabled = false;
            source = "Unknown";
            label = "未知";
        }

        private static void OpenGraphicsSettings()
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "ms-settings:display-advancedgraphics",
                UseShellExecute = false
            });
        }

        private static string GetTuneBaselinePath()
        {
            return Path.Combine(StateDir, "tune-baseline.json");
        }

        private static List<PowerPlanInfo> QueryPowerPlans()
        {
            List<PowerPlanInfo> plans = new List<PowerPlanInfo>();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powercfg.exe",
                    Arguments = "/list",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.Default,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return plans;
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string line in lines)
                    {
                        Match m = PowerPlanLineRx.Match(line);
                        if (!m.Success) continue;
                        plans.Add(new PowerPlanInfo
                        {
                            guid = m.Groups[1].Value.ToLowerInvariant(),
                            name = m.Groups[2].Value.Trim(),
                            active = !string.IsNullOrEmpty(m.Groups[3].Value)
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("QueryPowerPlans", ex);
            }
            return plans;
        }

        private static bool IsUltimatePowerPlan(PowerPlanInfo plan)
        {
            if (plan == null) return false;
            if (string.Equals(plan.guid, "e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase))
                return true;
            string n = plan.name ?? "";
            return n.IndexOf("卓越性能", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsHighPowerPlan(PowerPlanInfo plan)
        {
            if (plan == null) return false;
            if (string.Equals(plan.guid, "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", StringComparison.OrdinalIgnoreCase))
                return true;
            string n = plan.name ?? "";
            return n.IndexOf("高性能", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("High performance", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static PowerPlanInfo FindDevFastPowerPlan(List<PowerPlanInfo> plans)
        {
            if (plans == null) return null;
            PowerPlanInfo ultimate = plans.FirstOrDefault(IsUltimatePowerPlan);
            if (ultimate != null) return ultimate;
            return plans.FirstOrDefault(IsHighPowerPlan);
        }

        private static bool TrySetPowerPlanByGuid(string rawGuid, List<PowerPlanInfo> whitelist, out string matchedName)
        {
            matchedName = "";
            if (string.IsNullOrWhiteSpace(rawGuid)) return false;
            string candidate = rawGuid.Trim();
            if (!StrictGuidRx.IsMatch(candidate)) return false;
            PowerPlanInfo target = whitelist.FirstOrDefault(p => string.Equals(p.guid, candidate, StringComparison.OrdinalIgnoreCase));
            if (target == null) return false;

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "powercfg.exe",
                Arguments = "/setactive " + target.guid,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process p = Process.Start(psi))
            {
                if (p == null) return false;
                p.WaitForExit(5000);
                if (p.ExitCode != 0) return false;
            }
            matchedName = target.name;
            return true;
        }

        private static bool ReadRegistryDwordBool(string subKeyPath, string valueName, bool defaultValue)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKeyPath, false))
                {
                    if (key == null) return defaultValue;
                    object val = key.GetValue(valueName, null);
                    if (val == null) return defaultValue;
                    return Convert.ToInt32(val, CultureInfo.InvariantCulture) != 0;
                }
            }
            catch
            {
                return defaultValue;
            }
        }

        private static void WriteRegistryDwordBool(string subKeyPath, string valueName, bool enable)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKeyPath))
            {
                if (key != null)
                {
                    key.SetValue(valueName, enable ? 1 : 0, RegistryValueKind.DWord);
                }
            }
        }

        private static bool ReadMinAnimate()
        {
            Native.ANIMATIONINFO ai = new Native.ANIMATIONINFO();
            ai.cbSize = (uint)Marshal.SizeOf(typeof(Native.ANIMATIONINFO));
            if (!Native.SystemParametersInfoW(Native.SPI_GETANIMATION, ai.cbSize, ref ai, 0))
                return true;
            return ai.iMinAnimate != 0;
        }

        private static void WriteMinAnimate(bool enable)
        {
            Native.ANIMATIONINFO ai = new Native.ANIMATIONINFO();
            ai.cbSize = (uint)Marshal.SizeOf(typeof(Native.ANIMATIONINFO));
            ai.iMinAnimate = enable ? 1 : 0;
            Native.SystemParametersInfoW(Native.SPI_SETANIMATION, ai.cbSize, ref ai, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
        }

        private static bool ReadSpiBool(uint getAction)
        {
            int val = 0;
            if (!Native.SystemParametersInfoW(getAction, 0, ref val, 0))
                return false;
            return val != 0;
        }

        private static void WriteSpiBool(uint setAction, bool enable, bool broadcast)
        {
            uint flags = broadcast
                ? (Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE)
                : Native.SPIF_UPDATEINIFILE;
            Native.SystemParametersInfoW(setAction, 0, new IntPtr(enable ? 1 : 0), flags);
        }

        private static void BroadcastImmersiveColorSet()
        {
            UIntPtr result;
            Native.SendMessageTimeoutW(
                new IntPtr(0xFFFF),
                Native.WM_SETTINGCHANGE,
                UIntPtr.Zero,
                "ImmersiveColorSet",
                Native.SMTO_ABORTIFHUNG,
                500,
                out result);
        }

        private static void ApplyUiEffects(bool enable)
        {
            WriteSpiBool(Native.SPI_SETDROPSHADOW, enable, false);
            WriteSpiBool(Native.SPI_SETMENUFADE, enable, false);
            WriteSpiBool(Native.SPI_SETSELECTIONFADE, enable, false);
            WriteSpiBool(Native.SPI_SETTOOLTIPANIMATION, enable, false);
            WriteSpiBool(Native.SPI_SETCOMBOBOXANIMATION, enable, false);
            WriteSpiBool(Native.SPI_SETLISTBOXSMOOTHSCROLLING, enable, true);
        }

        private static TuneBaseline CaptureCurrentTuneBaseline(List<PowerPlanInfo> plans)
        {
            PowerPlanInfo activePlan = plans.FirstOrDefault(p => p.active);
            string activePlanGuid = activePlan != null ? activePlan.guid : "";
            int acAspmIdx;
            bool hasAspm = TryQueryPcieAspmAcIndex(out acAspmIdx);
            RegReadStatus dxStatus;
            string dxRaw = ReadDirectXUserGlobalSettings(out dxStatus);
            string swapVal = null;
            bool hasSwapKey = (dxStatus == RegReadStatus.Present) && TryExtractSwapEffectUpgradeValue(dxRaw, out swapVal);
            return new TuneBaseline
            {
                SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                PowerPlanGuid = activePlanGuid,
                EnableTransparency = ReadRegistryDwordBool(RegPersonalizePath, "EnableTransparency", true),
                MinAnimate = ReadMinAnimate(),
                TaskbarAnimations = ReadRegistryDwordBool(RegExplorerAdvancedPath, "TaskbarAnimations", true),
                DropShadow = ReadSpiBool(Native.SPI_GETDROPSHADOW),
                MenuFade = ReadSpiBool(Native.SPI_GETMENUFADE),
                SelectionFade = ReadSpiBool(Native.SPI_GETSELECTIONFADE),
                TooltipAnimation = ReadSpiBool(Native.SPI_GETTOOLTIPANIMATION),
                ComboBoxAnimation = ReadSpiBool(Native.SPI_GETCOMBOBOXANIMATION),
                ListBoxSmoothScrolling = ReadSpiBool(Native.SPI_GETLISTBOXSMOOTHSCROLLING),
                AutoGameModeEnabled = ReadRegistryDwordBool(RegGameBarPath, "AutoGameModeEnabled", true),
                PcieAspmAcIndex = hasAspm ? (int?)acAspmIdx : null,
                PcieAspmPlanGuid = hasAspm ? activePlanGuid : null,
                HasDirectXGlobalSettings = dxStatus != RegReadStatus.Error ? (bool?)(dxStatus == RegReadStatus.Present) : null,
                DirectXUserGlobalSettings = dxStatus == RegReadStatus.Present ? dxRaw : null,
                HasSwapEffectUpgradeKey = dxStatus != RegReadStatus.Error ? (bool?)hasSwapKey : null,
                SwapEffectUpgradeValue = hasSwapKey ? swapVal : null
            };
        }

        private static void EnsureTuneBaselineLocked(List<PowerPlanInfo> plans)
        {
            string baselinePath = GetTuneBaselinePath();
            if (!File.Exists(baselinePath))
            {
                SaveJson(baselinePath, CaptureCurrentTuneBaseline(plans));
                return;
            }

            TuneBaseline existing = LoadJsonOrDefault<TuneBaseline>(baselinePath, null);
            if (existing == null)
            {
                SaveJson(baselinePath, CaptureCurrentTuneBaseline(plans));
                return;
            }

            bool dirty = false;
            PowerPlanInfo activePlan = plans.FirstOrDefault(p => p.active);
            string activePlanGuid = activePlan != null ? activePlan.guid : "";
            if (!existing.PcieAspmAcIndex.HasValue)
            {
                int acAspmIdx;
                if (TryQueryPcieAspmAcIndex(out acAspmIdx))
                {
                    existing.PcieAspmAcIndex = acAspmIdx;
                    existing.PcieAspmPlanGuid = activePlanGuid;
                    dirty = true;
                }
            }
            else if (string.IsNullOrWhiteSpace(existing.PcieAspmPlanGuid) && !string.IsNullOrWhiteSpace(activePlanGuid))
            {
                existing.PcieAspmPlanGuid = !string.IsNullOrWhiteSpace(existing.PowerPlanGuid) ? existing.PowerPlanGuid : activePlanGuid;
                dirty = true;
            }

            if (!existing.HasDirectXGlobalSettings.HasValue || !existing.HasSwapEffectUpgradeKey.HasValue)
            {
                RegReadStatus dxStatus;
                string dxRaw = ReadDirectXUserGlobalSettings(out dxStatus);
                if (dxStatus != RegReadStatus.Error)
                {
                    string swapVal = null;
                    bool hasSwapKey = (dxStatus == RegReadStatus.Present) && TryExtractSwapEffectUpgradeValue(dxRaw, out swapVal);
                    if (!existing.HasDirectXGlobalSettings.HasValue)
                    {
                        existing.HasDirectXGlobalSettings = (dxStatus == RegReadStatus.Present);
                        existing.DirectXUserGlobalSettings = (dxStatus == RegReadStatus.Present) ? dxRaw : null;
                    }
                    if (!existing.HasSwapEffectUpgradeKey.HasValue)
                    {
                        existing.HasSwapEffectUpgradeKey = hasSwapKey;
                        existing.SwapEffectUpgradeValue = hasSwapKey ? swapVal : null;
                    }
                    dirty = true;
                }
            }
            if (dirty) SaveJson(baselinePath, existing);
        }

        private static object ReadTuneStatePayload()
        {
            lock (TuneLock)
            {
                return ReadTuneStatePayloadLocked();
            }
        }

        private static object ReadTuneStatePayloadLocked()
        {
            List<PowerPlanInfo> plans = QueryPowerPlans();
            PowerPlanInfo activePlan = plans.FirstOrDefault(p => p.active);
            string activeGuid = activePlan != null ? activePlan.guid : "";

            bool transparency = ReadRegistryDwordBool(RegPersonalizePath, "EnableTransparency", true);
            bool minAnim = ReadMinAnimate();
            bool taskbarAnim = ReadRegistryDwordBool(RegExplorerAdvancedPath, "TaskbarAnimations", true);
            bool windowAnim = minAnim || taskbarAnim;

            bool uiEffects = ReadSpiBool(Native.SPI_GETDROPSHADOW)
                || ReadSpiBool(Native.SPI_GETMENUFADE)
                || ReadSpiBool(Native.SPI_GETSELECTIONFADE)
                || ReadSpiBool(Native.SPI_GETTOOLTIPANIMATION)
                || ReadSpiBool(Native.SPI_GETCOMBOBOXANIMATION)
                || ReadSpiBool(Native.SPI_GETLISTBOXSMOOTHSCROLLING);

            bool gameMode = ReadRegistryDwordBool(RegGameBarPath, "AutoGameModeEnabled", true);

            int pcieAspmAcIndex;
            bool pcieAspmSupported = TryQueryPcieAspmAcIndex(out pcieAspmAcIndex);
            bool pcieAspmOff = pcieAspmSupported && pcieAspmAcIndex == 0;

            bool windowedSwapSupported = IsWin11OrLater();
            bool windowedSwapUpgrade = false;
            if (windowedSwapSupported)
            {
                RegReadStatus dxStatus;
                string dxRaw = ReadDirectXUserGlobalSettings(out dxStatus);
                if (dxStatus == RegReadStatus.Error)
                    windowedSwapSupported = false;
                else
                    windowedSwapUpgrade = (dxStatus == RegReadStatus.Present) && IsSwapEffectUpgradeEnabled(dxRaw);
            }

            bool hagsSupported, hagsEnabled;
            string hagsSource, hagsLabel;
            QueryHagsStatus(out hagsSupported, out hagsEnabled, out hagsSource, out hagsLabel);

            string baselinePath = GetTuneBaselinePath();
            bool hasBaseline = false;
            string baselineSavedAt = null;
            if (File.Exists(baselinePath))
            {
                TuneBaseline existing = LoadJsonOrDefault<TuneBaseline>(baselinePath, null);
                if (existing != null)
                {
                    hasBaseline = true;
                    baselineSavedAt = existing.SavedAt;
                }
            }

            int optimizableCount = 0;
            if (activePlan != null && !IsUltimatePowerPlan(activePlan) && !IsHighPowerPlan(activePlan))
                optimizableCount++;
            if (transparency) optimizableCount++;
            if (windowAnim) optimizableCount++;
            if (uiEffects) optimizableCount++;
            if (!gameMode) optimizableCount++;
            if (pcieAspmSupported && !pcieAspmOff) optimizableCount++;
            if (windowedSwapSupported && !windowedSwapUpgrade) optimizableCount++;

            return new
            {
                ok = true,
                powerPlanGuid = activeGuid,
                powerPlans = plans,
                transparency = transparency,
                windowAnim = windowAnim,
                uiEffects = uiEffects,
                gameMode = gameMode,
                pcieAspmSupported = pcieAspmSupported,
                pcieAspmOff = pcieAspmOff,
                pcieAspmAcIndex = pcieAspmAcIndex,
                windowedSwapSupported = windowedSwapSupported,
                windowedSwapUpgrade = windowedSwapUpgrade,
                hagsSupported = hagsSupported,
                hagsEnabled = hagsEnabled,
                hagsSource = hagsSource,
                hagsLabel = hagsLabel,
                hasBaseline = hasBaseline,
                baselineSavedAt = baselineSavedAt,
                optimizableCount = optimizableCount
            };
        }

        private static bool TryExtractBool(object raw, out bool val)
        {
            if (raw is bool)
            {
                val = (bool)raw;
                return true;
            }
            val = false;
            return false;
        }

        private static string HandleTuneApplyRequest(string bodyPart, out string httpStatus)
        {
            httpStatus = "400 Bad Request";
            Dictionary<string, object> payload = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(bodyPart))
                    payload = Json.Deserialize<Dictionary<string, object>>(bodyPart);
            }
            catch
            {
                payload = null;
            }
            if (payload == null)
                return "{\"ok\":false,\"error\":\"invalid_param\"}";

            object actObj;
            if (!payload.TryGetValue("action", out actObj) || !(actObj is string))
                return "{\"ok\":false,\"error\":\"invalid_param\"}";

            string action = ((string)actObj).Trim().ToLowerInvariant();
            lock (TuneLock)
            {
                if (action == "set")
                {
                    object keyObj, valObj;
                    if (!payload.TryGetValue("key", out keyObj) || !(keyObj is string) || !payload.TryGetValue("value", out valObj))
                        return "{\"ok\":false,\"error\":\"invalid_param\"}";

                    string key = ((string)keyObj).Trim();
                    List<PowerPlanInfo> plans = QueryPowerPlans();
                    string message = "";

                    if (key == "powerPlanGuid")
                    {
                        string targetGuid = valObj as string;
                        if (string.IsNullOrWhiteSpace(targetGuid) || !StrictGuidRx.IsMatch(targetGuid.Trim()))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        PowerPlanInfo whitelisted = plans.FirstOrDefault(p => string.Equals(p.guid, targetGuid.Trim(), StringComparison.OrdinalIgnoreCase));
                        if (whitelisted == null)
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";

                        EnsureTuneBaselineLocked(plans);
                        string matchedName;
                        if (!TrySetPowerPlanByGuid(whitelisted.guid, plans, out matchedName))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        message = string.Format("电源方案已切换为「{0}」。", matchedName);
                    }
                    else if (key == "transparency")
                    {
                        bool enable;
                        if (!TryExtractBool(valObj, out enable))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        EnsureTuneBaselineLocked(plans);
                        WriteRegistryDwordBool(RegPersonalizePath, "EnableTransparency", enable);
                        BroadcastImmersiveColorSet();
                        message = enable ? "已开启窗口透明毛玻璃效果。" : "已关闭窗口透明毛玻璃效果。";
                    }
                    else if (key == "windowAnim")
                    {
                        bool enable;
                        if (!TryExtractBool(valObj, out enable))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        EnsureTuneBaselineLocked(plans);
                        WriteMinAnimate(enable);
                        WriteRegistryDwordBool(RegExplorerAdvancedPath, "TaskbarAnimations", enable);
                        message = enable ? "已开启窗口与任务栏动画。" : "已关闭窗口与任务栏动画。";
                    }
                    else if (key == "uiEffects")
                    {
                        bool enable;
                        if (!TryExtractBool(valObj, out enable))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        EnsureTuneBaselineLocked(plans);
                        ApplyUiEffects(enable);
                        message = enable ? "已开启菜单淡入与阴影特效。" : "已关闭菜单淡入与阴影特效（保留字体平滑、拖拽显内容与缩略图）。";
                    }
                    else if (key == "gameMode")
                    {
                        bool enable;
                        if (!TryExtractBool(valObj, out enable))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        EnsureTuneBaselineLocked(plans);
                        WriteRegistryDwordBool(RegGameBarPath, "AutoGameModeEnabled", enable);
                        message = enable ? "已开启 Windows 游戏模式。" : "已关闭 Windows 游戏模式。";
                    }
                    else if (key == "pcieAspmOff")
                    {
                        bool off;
                        int curIdx;
                        if (!TryExtractBool(valObj, out off) || !TryQueryPcieAspmAcIndex(out curIdx))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        EnsureTuneBaselineLocked(plans);
                        if (!TrySetPcieAspmAcIndex(off ? 0 : 2))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        message = off ? "插电态已关闭 PCIe 显卡链路休眠（AC ASPM=0）。" : "插电态已恢复 PCIe 链路省电（AC ASPM=2）。";
                    }
                    else if (key == "windowedSwapUpgrade")
                    {
                        bool enable;
                        if (!IsWin11OrLater() || !TryExtractBool(valObj, out enable))
                            return "{\"ok\":false,\"error\":\"invalid_param\"}";
                        EnsureTuneBaselineLocked(plans);
                        if (!WriteWindowedSwapUpgrade(enable))
                            return "{\"ok\":false,\"error\":\"internal_error\"}";
                        message = enable ? "已开启 Win11 窗口化渲染直通（SwapEffectUpgradeEnable=1）。" : "已关闭 Win11 窗口化渲染直通。";
                    }
                    else
                    {
                        return "{\"ok\":false,\"error\":\"invalid_param\"}";
                    }

                    AppendEvent(DateTime.Now, "action", "性能调优", message);
                    httpStatus = "200 OK";
                    return Json.Serialize(new
                    {
                        ok = true,
                        message = message,
                        state = ReadTuneStatePayloadLocked()
                    });
                }

                if (action == "preset")
                {
                    object nameObj;
                    if (!payload.TryGetValue("name", out nameObj) || !(nameObj is string))
                        return "{\"ok\":false,\"error\":\"invalid_param\"}";
                    string presetName = ((string)nameObj).Trim().ToLowerInvariant();
                    if (presetName != "dev_fast")
                        return "{\"ok\":false,\"error\":\"invalid_param\"}";

                    List<PowerPlanInfo> plans = QueryPowerPlans();
                    EnsureTuneBaselineLocked(plans);

                    PowerPlanInfo fastPlan = FindDevFastPowerPlan(plans);
                    string planNote = "";
                    if (fastPlan != null)
                    {
                        string matchedName;
                        if (TrySetPowerPlanByGuid(fastPlan.guid, plans, out matchedName))
                            planNote = "电源=" + matchedName + "，";
                    }
                    WriteRegistryDwordBool(RegPersonalizePath, "EnableTransparency", false);
                    BroadcastImmersiveColorSet();
                    WriteMinAnimate(false);
                    WriteRegistryDwordBool(RegExplorerAdvancedPath, "TaskbarAnimations", false);
                    ApplyUiEffects(false);
                    WriteRegistryDwordBool(RegGameBarPath, "AutoGameModeEnabled", true);

                    List<string> gpuNotes = new List<string>();
                    int curAspmIdx;
                    if (TryQueryPcieAspmAcIndex(out curAspmIdx))
                    {
                        if (fastPlan != null)
                        {
                            string baselinePath = GetTuneBaselinePath();
                            TuneBaseline snap = LoadJsonOrDefault<TuneBaseline>(baselinePath, null);
                            if (snap != null
                                && !string.Equals(fastPlan.guid, snap.PcieAspmPlanGuid ?? snap.PowerPlanGuid, StringComparison.OrdinalIgnoreCase)
                                && string.IsNullOrWhiteSpace(snap.SecondaryAspmPlanGuid))
                            {
                                snap.SecondaryAspmPlanGuid = fastPlan.guid;
                                snap.SecondaryAspmAcIndex = curAspmIdx;
                                SaveJson(baselinePath, snap);
                            }
                        }
                        if (TrySetPcieAspmAcIndex(0))
                            gpuNotes.Add("关闭插电态 PCIe 休眠");
                    }
                    if (IsWin11OrLater() && WriteWindowedSwapUpgrade(true))
                        gpuNotes.Add("开启窗口化渲染直通");
                    string gpuSuffix = gpuNotes.Count > 0 ? "，" + string.Join("、", gpuNotes) : "";

                    string message = string.Format("已应用「一键开发提速」：{0}关闭透明/动画/淡入阴影，开启游戏模式{1}（保留字体平滑、拖拽显内容与缩略图）。", planNote, gpuSuffix);
                    AppendEvent(DateTime.Now, "action", "性能调优", message);
                    httpStatus = "200 OK";
                    return Json.Serialize(new
                    {
                        ok = true,
                        message = message,
                        state = ReadTuneStatePayloadLocked()
                    });
                }

                if (action == "restore")
                {
                    string message;
                    if (!RestoreTuneBaselineLocked(out message))
                        return "{\"ok\":false,\"error\":\"no_baseline\"}";

                    httpStatus = "200 OK";
                    return Json.Serialize(new
                    {
                        ok = true,
                        message = message,
                        state = ReadTuneStatePayloadLocked()
                    });
                }

                return "{\"ok\":false,\"error\":\"invalid_param\"}";
            }
        }

        private static bool RestoreTuneBaselineLocked(out string message)
        {
            message = "未找到初始基线快照，无需还原。";
            string baselinePath = GetTuneBaselinePath();
            if (!File.Exists(baselinePath))
                return false;

            TuneBaseline snap = LoadJsonOrDefault<TuneBaseline>(baselinePath, null);
            if (snap == null)
            {
                message = "初始基线快照文件损坏，无法解析 JSON。";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(snap.SecondaryAspmPlanGuid)
                && StrictGuidRx.IsMatch(snap.SecondaryAspmPlanGuid.Trim())
                && snap.SecondaryAspmAcIndex.HasValue
                && snap.SecondaryAspmAcIndex.Value >= 0
                && snap.SecondaryAspmAcIndex.Value <= 2)
            {
                TrySetPcieAspmAcIndex(snap.SecondaryAspmPlanGuid.Trim(), snap.SecondaryAspmAcIndex.Value);
            }

            List<PowerPlanInfo> plans = QueryPowerPlans();
            if (!string.IsNullOrWhiteSpace(snap.PowerPlanGuid))
            {
                string ignoredName;
                TrySetPowerPlanByGuid(snap.PowerPlanGuid, plans, out ignoredName);
            }
            WriteRegistryDwordBool(RegPersonalizePath, "EnableTransparency", snap.EnableTransparency);
            BroadcastImmersiveColorSet();
            WriteMinAnimate(snap.MinAnimate);
            WriteRegistryDwordBool(RegExplorerAdvancedPath, "TaskbarAnimations", snap.TaskbarAnimations);
            WriteSpiBool(Native.SPI_SETDROPSHADOW, snap.DropShadow, false);
            WriteSpiBool(Native.SPI_SETMENUFADE, snap.MenuFade, false);
            WriteSpiBool(Native.SPI_SETSELECTIONFADE, snap.SelectionFade, false);
            WriteSpiBool(Native.SPI_SETTOOLTIPANIMATION, snap.TooltipAnimation, false);
            WriteSpiBool(Native.SPI_SETCOMBOBOXANIMATION, snap.ComboBoxAnimation, false);
            WriteSpiBool(Native.SPI_SETLISTBOXSMOOTHSCROLLING, snap.ListBoxSmoothScrolling, true);
            WriteRegistryDwordBool(RegGameBarPath, "AutoGameModeEnabled", snap.AutoGameModeEnabled);
            if (snap.PcieAspmAcIndex.HasValue && snap.PcieAspmAcIndex.Value >= 0 && snap.PcieAspmAcIndex.Value <= 2)
            {
                string aspmScheme = (!string.IsNullOrWhiteSpace(snap.PcieAspmPlanGuid) && StrictGuidRx.IsMatch(snap.PcieAspmPlanGuid.Trim()))
                    ? snap.PcieAspmPlanGuid.Trim()
                    : ((!string.IsNullOrWhiteSpace(snap.PowerPlanGuid) && StrictGuidRx.IsMatch(snap.PowerPlanGuid.Trim()))
                        ? snap.PowerPlanGuid.Trim()
                        : "SCHEME_CURRENT");
                TrySetPcieAspmAcIndex(aspmScheme, snap.PcieAspmAcIndex.Value);
            }
            if (snap.HasDirectXGlobalSettings.HasValue || snap.HasSwapEffectUpgradeKey.HasValue)
            {
                RestoreSwapEffectUpgradeSetting(
                    snap.HasDirectXGlobalSettings,
                    snap.HasSwapEffectUpgradeKey,
                    snap.SwapEffectUpgradeValue,
                    snap.DirectXUserGlobalSettings);
            }

            message = string.Format("已按初始快照（{0}）还原全部系统与 GPU 调度设置。", snap.SavedAt ?? "未知时间");
            AppendEvent(DateTime.Now, "action", "性能调优回滚", message);
            return true;
        }

        private static int HandleCliRestoreBaseline()
        {
            try
            {
                lock (TuneLock)
                {
                    string message;
                    bool restored = RestoreTuneBaselineLocked(out message);
                    WriteCliResult(message);
                    return restored ? 0 : 1;
                }
            }
            catch (Exception ex)
            {
                LogError("CliRestoreBaseline", ex);
                WriteCliResult("基线快照还原失败：" + ex.Message);
                return 1;
            }
        }

        private static Dictionary<int, ProcSnap> QueryProcessSnapshotReadOnly()
        {
            Dictionary<int, ProcSnap> map = new Dictionary<int, ProcSnap>(256);
            int bufSize = 512 * 1024;
            IntPtr procBuf = IntPtr.Zero;
            try
            {
                procBuf = Marshal.AllocHGlobal(bufSize);
                int retLen;
                int status = Native.NtQuerySystemInformation(5, procBuf, bufSize, out retLen);
                while (status == unchecked((int)0xC0000004))
                {
                    int nextSize = Math.Max(bufSize * 2, retLen + 65536);
                    IntPtr nextBuf = Marshal.AllocHGlobal(nextSize);
                    Marshal.FreeHGlobal(procBuf);
                    procBuf = nextBuf;
                    bufSize = nextSize;
                    status = Native.NtQuerySystemInformation(5, procBuf, bufSize, out retLen);
                }
                if (status < 0) return map;

                IntPtr cur = procBuf;
                while (true)
                {
                    int nextOffset = Marshal.ReadInt32(cur, 0x00);
                    long createTime = Marshal.ReadInt64(cur, 0x20);
                    ushort nameLen = (ushort)Marshal.ReadInt16(cur, 0x38);
                    IntPtr namePtr = Marshal.ReadIntPtr(cur, 0x40);
                    int pid = (int)Marshal.ReadInt64(cur, 0x50);
                    int ppid = (int)Marshal.ReadInt64(cur, 0x58);

                    string rawName = (namePtr != IntPtr.Zero && nameLen > 0)
                        ? Marshal.PtrToStringUni(namePtr, nameLen / 2)
                        : (pid == 0 ? "Idle" : "System");
                    if (rawName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        rawName = rawName.Substring(0, rawName.Length - 4);

                    if (pid > 0 && !map.ContainsKey(pid))
                    {
                        map[pid] = new ProcSnap
                        {
                            Pid = pid,
                            ParentPid = ppid,
                            Name = rawName,
                            CreateTime = createTime
                        };
                    }

                    if (nextOffset == 0) break;
                    cur = IntPtr.Add(cur, nextOffset);
                }
            }
            finally
            {
                if (procBuf != IntPtr.Zero) Marshal.FreeHGlobal(procBuf);
            }
            return map;
        }

        private static Dictionary<int, ulong> QueryWddmLocalVramByPid()
        {
            // Must use LocalUsage only; DedicatedUsage inflates dwm/remote hosts by GBs via cross-process shared desktop surfaces.
            Dictionary<int, ulong> map = new Dictionary<int, ulong>();
            try
            {
                using (var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT Name, LocalUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory"))
                using (var results = searcher.Get())
                {
                    foreach (var obj in results)
                    {
                        using (obj)
                        {
                            string instName = Convert.ToString(obj["Name"], CultureInfo.InvariantCulture) ?? "";
                            Match m = WddmPidRx.Match(instName);
                            if (!m.Success) continue;
                            int pid;
                            if (!int.TryParse(m.Groups[1].Value, out pid) || pid <= 4) continue;
                            object rawVal = obj["LocalUsage"];
                            if (rawVal == null) continue;
                            ulong bytes = Convert.ToUInt64(rawVal, CultureInfo.InvariantCulture);
                            if (bytes == 0) continue;
                            ulong prev;
                            map.TryGetValue(pid, out prev);
                            map[pid] = prev + bytes;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("QueryWddmLocalVramByPid", ex);
            }
            return map;
        }

        private static Dictionary<int, string> QueryCommandLinesForPids(IEnumerable<int> pids)
        {
            Dictionary<int, string> map = new Dictionary<int, string>();
            List<int> uniq = pids.Where(p => p > 4).Distinct().ToList();
            if (uniq.Count == 0) return map;
            try
            {
                string filter = string.Join(" OR ", uniq.Select(p => "ProcessId = " + p.ToString(CultureInfo.InvariantCulture)));
                using (var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT ProcessId, CommandLine FROM Win32_Process WHERE " + filter))
                using (var results = searcher.Get())
                {
                    foreach (var obj in results)
                    {
                        using (obj)
                        {
                            int pid = Convert.ToInt32(obj["ProcessId"], CultureInfo.InvariantCulture);
                            string cmd = Convert.ToString(obj["CommandLine"], CultureInfo.InvariantCulture) ?? "";
                            map[pid] = cmd;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("QueryCommandLinesForPids", ex);
            }
            return map;
        }

        private static List<ProcSnap> GetAncestorChain(int pid, Dictionary<int, ProcSnap> byPid)
        {
            List<ProcSnap> chain = new List<ProcSnap>();
            HashSet<int> visited = new HashSet<int>();
            int curPid = pid;
            for (int depth = 0; depth < 16; depth++)
            {
                ProcSnap node;
                if (!byPid.TryGetValue(curPid, out node) || !visited.Add(curPid))
                    break;
                chain.Add(node);
                if (node.ParentPid <= 4 || node.ParentPid == curPid) break;
                curPid = node.ParentPid;
            }
            return chain;
        }

        private static HashSet<int> CollectAppTreePids(int pid, Dictionary<int, ProcSnap> byPid)
        {
            HashSet<int> set = new HashSet<int>();
            if (pid <= 4) return set;
            foreach (ProcSnap node in GetAncestorChain(pid, byPid))
            {
                if (set.Count > 0 && ProcessTreeStopLaunchers.Contains(node.Name ?? ""))
                    break;
                set.Add(node.Pid);
                if (ProcessTreeStopLaunchers.Contains(node.Name ?? ""))
                    break;
            }
            return set;
        }

        private static string GetVramFriendlyBaseName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return "未知进程";
            string friendly;
            return VramFriendlyNames.TryGetValue(rawName, out friendly) ? friendly : rawName;
        }

        private static VramProcRole ClassifyVramProcess(
            ProcSnap proc,
            string cmdLine,
            int fgPid,
            HashSet<int> fgAppTreePids,
            Dictionary<int, ProcSnap> byPid,
            out string displayName,
            out string roleLabel)
        {
            string name = proc.Name ?? "";
            int selfPid = Process.GetCurrentProcess().Id;
            List<ProcSnap> chain = GetAncestorChain(proc.Pid, byPid);

            if (proc.Pid == selfPid || VramShellHosts.Contains(name))
            {
                displayName = GetVramFriendlyBaseName(name);
                roleLabel = "命令行/守护保护";
                return VramProcRole.ProtectedShellOrAgent;
            }

            bool isRemoteAncestor = chain.Skip(1).Any(a => VramRemoteAncestors.Contains(a.Name ?? ""));
            if (VramSystemAndRemote.Contains(name) || isRemoteAncestor)
            {
                displayName = GetVramFriendlyBaseName(name);
                roleLabel = "系统/远控核心";
                return VramProcRole.ProtectedSystemOrRemote;
            }

            bool isOrcaTree = chain.Any(a => string.Equals(a.Name, "orca", StringComparison.OrdinalIgnoreCase));
            if (isOrcaTree)
            {
                displayName = GpuProcessArgRx.IsMatch(cmdLine ?? "") ? "Orca 渲染子进程" : "Orca 宿主";
                roleLabel = "Orca 宿主保护";
                return VramProcRole.ProtectedHostOrForeground;
            }

            HashSet<int> procAppTree = CollectAppTreePids(proc.Pid, byPid);
            bool isForegroundTree = (fgPid > 4)
                && (proc.Pid == fgPid || procAppTree.Overlaps(fgAppTreePids));
            if (isForegroundTree)
            {
                displayName = GpuProcessArgRx.IsMatch(cmdLine ?? "")
                    ? GetVramFriendlyBaseName(name) + " 渲染子进程"
                    : GetVramFriendlyBaseName(name);
                roleLabel = "前台活动保护";
                return VramProcRole.ProtectedHostOrForeground;
            }

            if (!string.IsNullOrEmpty(cmdLine) && GpuProcessArgRx.IsMatch(cmdLine))
            {
                ProcSnap parent;
                bool hasValidHostParent = byPid.TryGetValue(proc.ParentPid, out parent)
                    && parent.Pid > 4
                    && parent.CreateTime <= proc.CreateTime
                    && !ProcessTreeStopLaunchers.Contains(parent.Name ?? "")
                    && !VramShellHosts.Contains(parent.Name ?? "");
                if (!hasValidHostParent)
                {
                    displayName = GetVramFriendlyBaseName(name);
                    roleLabel = "独立主进程";
                    return VramProcRole.StandaloneWorkload;
                }

                if (string.Equals(name, "msedgewebview2", StringComparison.OrdinalIgnoreCase))
                {
                    ProcSnap hostNode = chain.Skip(1).FirstOrDefault(a =>
                        !string.Equals(a.Name, "msedgewebview2", StringComparison.OrdinalIgnoreCase)
                        && !ProcessTreeStopLaunchers.Contains(a.Name ?? ""));
                    displayName = hostNode != null
                        ? string.Format("WebView2 ({0}) 渲染子进程", GetVramFriendlyBaseName(hostNode.Name))
                        : "WebView2 渲染子进程";
                }
                else
                {
                    displayName = GetVramFriendlyBaseName(name) + " 渲染子进程";
                }
                roleLabel = "可无损重置";
                return VramProcRole.ReclaimableGpuSubprocess;
            }

            displayName = GetVramFriendlyBaseName(name);
            roleLabel = (string.Equals(name, "ollama", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "python", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "pythonw", StringComparison.OrdinalIgnoreCase))
                ? "本地计算/模型"
                : "独立主进程";
            return VramProcRole.StandaloneWorkload;
        }

        private static bool QueryGlobalVramGb(bool queryName, out double usedGb, out double totalGb, out string gpuName)
        {
            if (Native.TryQueryNvmlVram(out usedGb, out totalGb, queryName, out gpuName))
                return true;
            return Native.TryQueryGpuVram(out usedGb, out totalGb, out gpuName);
        }

        private static object ScanVramProcesses()
        {
            double usedGb, totalGb;
            string probedGpuName;
            bool hasGpu = QueryGlobalVramGb(string.IsNullOrEmpty(CachedGpuName), out usedGb, out totalGb, out probedGpuName);
            if (string.IsNullOrEmpty(CachedGpuName) && !string.IsNullOrEmpty(probedGpuName))
                CachedGpuName = ShortenGpuName(probedGpuName);
            string gpuName = !string.IsNullOrEmpty(CachedGpuName) ? CachedGpuName : (hasGpu ? "GPU" : "");
            double vramPct = (hasGpu && totalGb > 0) ? Math.Round(usedGb * 100.0 / totalGb, 1) : 0;

            Dictionary<int, ulong> nvmlMap = Native.TryQueryNvmlProcessVram();
            Dictionary<int, ulong> wddmMap = QueryWddmLocalVramByPid();
            Dictionary<int, ProcSnap> byPid = QueryProcessSnapshotReadOnly();

            uint fgPidU = 0;
            IntPtr fgHwnd = Native.GetForegroundWindow();
            if (fgHwnd != IntPtr.Zero) Native.GetWindowThreadProcessId(fgHwnd, out fgPidU);
            int fgPid = (int)fgPidU;
            HashSet<int> fgAppTreePids = CollectAppTreePids(fgPid, byPid);

            HashSet<int> allPids = new HashSet<int>(nvmlMap.Keys);
            allPids.UnionWith(wddmMap.Keys);

            var rawCandidates = new List<VramCandidate>();
            foreach (int pid in allPids)
            {
                if (!byPid.ContainsKey(pid)) continue;
                ulong nvBytes = 0, wdBytes = 0;
                nvmlMap.TryGetValue(pid, out nvBytes);
                wddmMap.TryGetValue(pid, out wdBytes);
                ulong physBytes = Math.Max(nvBytes, wdBytes);
                double mb = physBytes / 1048576.0;
                if (mb < 4.0) continue;
                string src = (nvBytes > 0 && wdBytes > 0) ? "NVML+WDDM" : (nvBytes > 0 ? "NVML" : "WDDM");
                rawCandidates.Add(new VramCandidate { Pid = pid, Bytes = physBytes, Source = src });
            }

            rawCandidates.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
            var topCandidates = rawCandidates.Take(24).ToList();
            Dictionary<int, string> cmdLines = QueryCommandLinesForPids(topCandidates.Select(c => c.Pid));

            List<VramProcItem> items = new List<VramProcItem>();
            double reclaimableMb = 0;
            int reclaimableCount = 0;

            foreach (VramCandidate cand in topCandidates)
            {
                if (items.Count >= 12) break;
                ProcSnap snap;
                if (!byPid.TryGetValue(cand.Pid, out snap)) continue;
                string cmdLine;
                cmdLines.TryGetValue(cand.Pid, out cmdLine);

                string displayName, roleLabel;
                VramProcRole role = ClassifyVramProcess(snap, cmdLine, fgPid, fgAppTreePids, byPid, out displayName, out roleLabel);
                double mb = Math.Round(cand.Bytes / 1048576.0, 1);
                bool canReclaim = (role == VramProcRole.ReclaimableGpuSubprocess);
                if (canReclaim)
                {
                    reclaimableMb += mb;
                    reclaimableCount++;
                }

                items.Add(new VramProcItem
                {
                    pid = snap.Pid,
                    createTime = snap.CreateTime.ToString(CultureInfo.InvariantCulture),
                    name = snap.Name,
                    displayName = displayName,
                    vramMb = mb,
                    role = role.ToString(),
                    roleLabel = roleLabel,
                    reclaimable = canReclaim,
                    source = cand.Source
                });
            }

            return new
            {
                ok = true,
                scannedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                gpuName = gpuName,
                usedGb = usedGb,
                totalGb = totalGb,
                usedMb = Math.Round(usedGb * 1024.0, 1),
                totalMb = Math.Round(totalGb * 1024.0, 1),
                vramPct = vramPct,
                reclaimableMb = Math.Round(reclaimableMb, 1),
                reclaimableCount = reclaimableCount,
                items = items
            };
        }

        private const uint ProcessTerminateAccess = 0x0001;
        private const uint ProcessQueryLimitedAccess = 0x1000;

        private static bool TryTerminateVerifiedProcess(int pid, long expectedCreateTime)
        {
            IntPtr hProc = Native.OpenProcess(ProcessTerminateAccess | ProcessQueryLimitedAccess, false, pid);
            if (hProc == IntPtr.Zero) return false;
            try
            {
                long creationTime, exitTime, kernelTime, userTime;
                if (!Native.GetProcessTimes(hProc, out creationTime, out exitTime, out kernelTime, out userTime))
                    return false;
                if (creationTime != expectedCreateTime)
                    return false;
                return Native.TerminateProcess(hProc, 1);
            }
            finally
            {
                Native.CloseHandle(hProc);
            }
        }

        private static bool TryQueryForegroundPidWithRetry(out int fgPid)
        {
            fgPid = 0;
            for (int i = 0; i < 3; i++)
            {
                uint pidU = 0;
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd != IntPtr.Zero)
                {
                    Native.GetWindowThreadProcessId(hwnd, out pidU);
                    if (pidU > 4)
                    {
                        fgPid = (int)pidU;
                        return true;
                    }
                }
                if (i < 2) Thread.Sleep(20);
            }
            return false;
        }

        private static string HandleVramReclaimRequest(string bodyPart, out string httpStatus)
        {
            httpStatus = "400 Bad Request";
            Dictionary<string, object> payload = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(bodyPart))
                    payload = Json.Deserialize<Dictionary<string, object>>(bodyPart);
            }
            catch
            {
                payload = null;
            }
            if (payload == null)
                return "{\"ok\":false,\"error\":\"invalid_param\"}";

            object targetsObj;
            if (!payload.TryGetValue("targets", out targetsObj) || !(targetsObj is System.Collections.ArrayList))
                return "{\"ok\":false,\"error\":\"invalid_param\"}";

            var rawList = (System.Collections.ArrayList)targetsObj;
            if (rawList.Count == 0 || rawList.Count > 12)
                return "{\"ok\":false,\"error\":\"invalid_param\"}";

            List<VramReclaimTarget> targets = new List<VramReclaimTarget>();
            HashSet<int> seenPids = new HashSet<int>();
            foreach (object entry in rawList)
            {
                var dict = entry as Dictionary<string, object>;
                if (dict == null) return "{\"ok\":false,\"error\":\"invalid_param\"}";
                object pidObj, ctObj;
                if (!dict.TryGetValue("pid", out pidObj) || !dict.TryGetValue("createTime", out ctObj))
                    return "{\"ok\":false,\"error\":\"invalid_param\"}";
                int pid;
                long ct;
                if (!int.TryParse(Convert.ToString(pidObj, CultureInfo.InvariantCulture), out pid) || pid <= 4)
                    return "{\"ok\":false,\"error\":\"invalid_param\"}";
                if (!long.TryParse(Convert.ToString(ctObj, CultureInfo.InvariantCulture), out ct) || ct <= 0)
                    return "{\"ok\":false,\"error\":\"invalid_param\"}";
                if (seenPids.Add(pid))
                    targets.Add(new VramReclaimTarget { pid = pid, createTime = ct });
            }

            int fgPid;
            if (!TryQueryForegroundPidWithRetry(out fgPid))
            {
                return Json.Serialize(new
                {
                    ok = false,
                    error = "foreground_unavailable",
                    reclaimed = new object[0],
                    rejected = targets.Select(t => new { pid = t.pid, reason = "foreground_unavailable" }).ToList()
                });
            }

            double beforeGb, totalGb;
            string ignoredGpu;
            QueryGlobalVramGb(false, out beforeGb, out totalGb, out ignoredGpu);
            double beforeUsedMb = Math.Round(beforeGb * 1024.0, 1);

            Dictionary<int, ProcSnap> byPid = QueryProcessSnapshotReadOnly();
            HashSet<int> fgAppTreePids = CollectAppTreePids(fgPid, byPid);
            Dictionary<int, string> cmdLines = QueryCommandLinesForPids(targets.Select(t => t.pid));

            var reclaimed = new List<object>();
            var rejected = new List<object>();

            foreach (VramReclaimTarget target in targets)
            {
                ProcSnap live;
                if (!byPid.TryGetValue(target.pid, out live) || live.CreateTime != target.createTime)
                {
                    rejected.Add(new { pid = target.pid, reason = "pid_mismatch_or_exited" });
                    continue;
                }

                string cmdLine;
                cmdLines.TryGetValue(target.pid, out cmdLine);
                string displayName, roleLabel;
                VramProcRole role = ClassifyVramProcess(live, cmdLine, fgPid, fgAppTreePids, byPid, out displayName, out roleLabel);
                if (role != VramProcRole.ReclaimableGpuSubprocess)
                {
                    rejected.Add(new { pid = target.pid, name = live.Name, role = role.ToString(), reason = "not_reclaimable_gpu_subprocess" });
                    continue;
                }

                int liveFgPid;
                if (!TryQueryForegroundPidWithRetry(out liveFgPid))
                {
                    rejected.Add(new { pid = target.pid, name = live.Name, reason = "foreground_unavailable" });
                    continue;
                }
                HashSet<int> liveFgTree = CollectAppTreePids(liveFgPid, byPid);
                HashSet<int> procAppTree = CollectAppTreePids(live.Pid, byPid);
                if (live.Pid == liveFgPid || procAppTree.Overlaps(liveFgTree))
                {
                    rejected.Add(new { pid = target.pid, name = live.Name, reason = "switched_to_foreground" });
                    continue;
                }

                if (TryTerminateVerifiedProcess(live.Pid, live.CreateTime))
                {
                    reclaimed.Add(new { pid = live.Pid, name = live.Name, displayName = displayName });
                }
                else
                {
                    rejected.Add(new { pid = live.Pid, name = live.Name, reason = "terminate_failed" });
                }
            }

            if (reclaimed.Count == 0)
            {
                httpStatus = "400 Bad Request";
                return Json.Serialize(new
                {
                    ok = false,
                    error = "reclaim_rejected",
                    reclaimed = reclaimed,
                    rejected = rejected
                });
            }

            Thread.Sleep(350);
            object latestScan = ScanVramProcesses();

            double afterGb, ignoredTotal;
            QueryGlobalVramGb(false, out afterGb, out ignoredTotal, out ignoredGpu);
            double afterUsedMb = Math.Round(afterGb * 1024.0, 1);
            double freedMb = Math.Round(Math.Max(0.0, beforeUsedMb - afterUsedMb), 1);

            AppendEvent(DateTime.Now, "action", "显存无损重置",
                string.Format(CultureInfo.InvariantCulture, "已无损重置 {0} 个后台渲染子进程，整机显存 {1:0.0} MB → {2:0.0} MB（释放 {3:0.0} MB）。",
                    reclaimed.Count, beforeUsedMb, afterUsedMb, freedMb));

            httpStatus = "200 OK";
            return Json.Serialize(new
            {
                ok = true,
                beforeUsedMb = beforeUsedMb,
                afterUsedMb = afterUsedMb,
                freedMb = freedMb,
                reclaimed = reclaimed,
                rejected = rejected,
                scan = latestScan
            });
        }

        private static void MaybeRefreshDiskSuggestions(double maxAgeHours)
        {
            try
            {
                string jsPath = Path.Combine(StateDir, "disk-suggestions.js");
                if (!File.Exists(jsPath) || (DateTime.UtcNow - File.GetLastWriteTimeUtc(jsPath)).TotalHours >= maxAgeHours || new FileInfo(jsPath).Length < 40)
                {
                    RunDiskSuggestionScan();
                }
            }
            catch (Exception ex)
            {
                LogError("MaybeRefreshDisk", ex);
            }
        }

        private static bool ValidateSessionToken(string candidate)
        {
            if (string.IsNullOrEmpty(SessionWriteToken) || string.IsNullOrEmpty(candidate))
                return false;
            string trimmed = candidate.Trim();
            if (trimmed.Length != SessionWriteToken.Length)
                return false;
            int diff = 0;
            for (int i = 0; i < SessionWriteToken.Length; i++)
                diff |= char.ToLowerInvariant(trimmed[i]) ^ char.ToLowerInvariant(SessionWriteToken[i]);
            return diff == 0;
        }

        private sealed class CleanDirTarget
        {
            public string DirPath;
            public DateTime? OlderThanLocal;
            public bool DeleteEmptyRoot;
        }

        private sealed class ResolvedCustomCleanDir
        {
            public string Id;
            public string Title;
            public string FullPath;
            public string Note;
            public int OlderThanDays;
        }

        private static readonly Regex CustomCleanIdRx = new Regex(@"^UC[_A-Z0-9-]{1,16}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DriveAbsPathRx = new Regex(@"^[A-Za-z]:[\\/]", RegexOptions.Compiled);
        private static readonly Regex VsUnpack83Rx = new Regex(@"^[a-z0-9]{8}\.[a-z0-9]{3}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static string NormalizeDirPath(string path)
        {
            return (path ?? "").Trim().TrimEnd('\\', '/');
        }

        private static bool IsPathEqualOrUnder(string path, string baseDir)
        {
            string p = NormalizeDirPath(path);
            string b = NormalizeDirPath(baseDir);
            if (string.IsNullOrEmpty(p) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(p, b, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSafeCustomCleanPath(string rawPath, out string fullPath)
        {
            fullPath = null;
            if (string.IsNullOrWhiteSpace(rawPath)) return false;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                if (string.IsNullOrWhiteSpace(expanded)) return false;
                if (expanded.StartsWith(@"\\", StringComparison.Ordinal)
                    || expanded.StartsWith("//", StringComparison.Ordinal)
                    || expanded.StartsWith(@"\??\", StringComparison.Ordinal))
                    return false;
                if (!DriveAbsPathRx.IsMatch(expanded))
                    return false;

                string resolved = Path.GetFullPath(expanded);
                string norm = NormalizeDirPath(resolved);
                if (string.IsNullOrEmpty(norm)) return false;

                string root = NormalizeDirPath(Path.GetPathRoot(resolved));
                if (string.Equals(norm, root, StringComparison.OrdinalIgnoreCase))
                    return false;

                if (!string.IsNullOrWhiteSpace(RootDir)
                    && (IsPathEqualOrUnder(norm, RootDir) || IsPathEqualOrUnder(RootDir, norm)))
                    return false;

                string[] forbiddenSubtrees =
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                };
                foreach (string fb in forbiddenSubtrees)
                {
                    if (!string.IsNullOrWhiteSpace(fb) && (IsPathEqualOrUnder(norm, fb) || IsPathEqualOrUnder(fb, norm)))
                        return false;
                }

                string[] forbiddenExactOrAncestor =
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                };
                foreach (string fa in forbiddenExactOrAncestor)
                {
                    if (!string.IsNullOrWhiteSpace(fa) && IsPathEqualOrUnder(fa, norm))
                        return false;
                }

                if (!Directory.Exists(resolved)) return false;
                DirectoryInfo cur = new DirectoryInfo(resolved);
                while (cur != null)
                {
                    if ((cur.Attributes & FileAttributes.ReparsePoint) != 0)
                        return false;
                    cur = cur.Parent;
                }

                fullPath = resolved;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<ResolvedCustomCleanDir> GetSafeCustomCleanDirs()
        {
            List<ResolvedCustomCleanDir> result = new List<ResolvedCustomCleanDir>();
            if (Config == null || Config.CustomCleanDirs == null || Config.CustomCleanDirs.Count == 0)
                return result;

            HashSet<string> usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CustomCleanDirConfig cfg in Config.CustomCleanDirs)
            {
                if (cfg == null || cfg.OlderThanDays < 0) continue;
                string fullPath;
                if (!IsSafeCustomCleanPath(cfg.Path, out fullPath)) continue;

                string id = (cfg.Id ?? "").Trim().ToUpperInvariant();
                if (!CustomCleanIdRx.IsMatch(id) || !usedIds.Add(id))
                {
                    id = "UC_" + ComputeSha256(NormalizeDirPath(fullPath).ToLowerInvariant()).Substring(0, 8).ToUpperInvariant();
                    if (!usedIds.Add(id)) continue;
                }

                result.Add(new ResolvedCustomCleanDir
                {
                    Id = id,
                    Title = string.IsNullOrWhiteSpace(cfg.Title) ? ("自定义清理目录 (" + Path.GetFileName(fullPath) + ")") : cfg.Title.Trim(),
                    FullPath = fullPath,
                    Note = string.IsNullOrWhiteSpace(cfg.Note) ? "用户在 config.json 中配置的自定义清理目录" : cfg.Note.Trim(),
                    OlderThanDays = cfg.OlderThanDays
                });
            }
            return result;
        }

        private static List<C1Target> GetC1VsInstallerTargets(string tempRoot, DateTime cutoff24h)
        {
            List<C1Target> targets = new List<C1Target>();
            try
            {
                DirectoryInfo tempDi = new DirectoryInfo(tempRoot);
                if (!tempDi.Exists) return targets;
                foreach (DirectoryInfo sub in tempDi.EnumerateDirectories())
                {
                    try
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (!VsUnpack83Rx.IsMatch(sub.Name) || sub.LastWriteTime >= cutoff24h) continue;
                        bool isVsUnpack = File.Exists(Path.Combine(sub.FullName, "InstallCleanup.exe"))
                                       || File.Exists(Path.Combine(sub.FullName, "feedback.exe"));
                        if (isVsUnpack || !Directory.EnumerateFileSystemEntries(sub.FullName).Any())
                        {
                            targets.Add(new C1Target { Dir = sub, IsVsUnpack = isVsUnpack });
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return targets;
        }

        private static string[] GetC3CrashDumpDirs(string localAppData)
        {
            return new[]
            {
                Path.Combine(localAppData, "CrashDumps"),
                Path.Combine(localAppData, "Microsoft", "Windows", "WER", "ReportArchive"),
                Path.Combine(localAppData, "Microsoft", "Windows", "WER", "ReportQueue")
            };
        }

        private static List<CleanDirTarget> GetC5UpdaterTargets(string roamAppData, string tempRoot, DateTime now)
        {
            List<CleanDirTarget> targets = new List<CleanDirTarget>();

            string roslynTmp = Path.Combine(tempRoot, "Roslyn");
            if (Directory.Exists(roslynTmp))
                targets.Add(new CleanDirTarget { DirPath = roslynTmp, OlderThanLocal = now.AddDays(-14), DeleteEmptyRoot = false });

            string larkUpd = Path.Combine(roamAppData, "LarkShell", "update");
            if (Directory.Exists(larkUpd))
                targets.Add(new CleanDirTarget { DirPath = larkUpd, OlderThanLocal = null, DeleteEmptyRoot = false });

            try
            {
                DirectoryInfo tempDi = new DirectoryInfo(tempRoot);
                if (tempDi.Exists)
                {
                    DateTime cutoff3d = now.AddDays(-3);
                    DateTime cutoff7d = now.AddDays(-7);
                    foreach (DirectoryInfo sub in tempDi.EnumerateDirectories())
                    {
                        try
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if (sub.Name.StartsWith("vscode-stable-", StringComparison.OrdinalIgnoreCase))
                            {
                                if (File.Exists(Path.Combine(sub.FullName, "session-ending.flag")) || sub.LastWriteTime < cutoff3d)
                                    targets.Add(new CleanDirTarget { DirPath = sub.FullName, OlderThanLocal = null, DeleteEmptyRoot = true });
                            }
                            else if (IsSafeTempPrefix(sub.Name) && sub.LastWriteTime < cutoff7d)
                            {
                                targets.Add(new CleanDirTarget { DirPath = sub.FullName, OlderThanLocal = cutoff7d, DeleteEmptyRoot = true });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return targets;
        }

        private static string[] GetC6PackageCacheDirs(string localAppData)
        {
            return new[]
            {
                Path.Combine(localAppData, "npm-cache", "_cacache"),
                Path.Combine(localAppData, "npm-cache", "_npx"),
                Path.Combine(localAppData, "pip", "Cache")
            };
        }

        private static List<string> GetC7BrowserCacheDirs(string localAppData, out List<string> matchedBrowsers)
        {
            List<string> cacheDirs = new List<string>();
            matchedBrowsers = new List<string>();
            var roots = new[]
            {
                Tuple.Create("Edge", Path.Combine(localAppData, "Microsoft", "Edge", "User Data")),
                Tuple.Create("Chrome", Path.Combine(localAppData, "Google", "Chrome", "User Data"))
            };

            foreach (var entry in roots)
            {
                if (!Directory.Exists(entry.Item2)) continue;
                bool foundForBrowser = false;
                try
                {
                    foreach (DirectoryInfo prof in new DirectoryInfo(entry.Item2).EnumerateDirectories())
                    {
                        if ((prof.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (!string.Equals(prof.Name, "Default", StringComparison.OrdinalIgnoreCase)
                            && !prof.Name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string c1 = Path.Combine(prof.FullName, "Cache");
                        string c2 = Path.Combine(prof.FullName, "Code Cache");
                        if (Directory.Exists(c1)) { cacheDirs.Add(c1); foundForBrowser = true; }
                        if (Directory.Exists(c2)) { cacheDirs.Add(c2); foundForBrowser = true; }
                    }
                }
                catch { }
                if (foundForBrowser) matchedBrowsers.Add(entry.Item1);
            }
            return cacheDirs;
        }

        private static long MeasureDirSafeBytes(string dirPath, int maxDepth, DateTime? olderThanLocal)
        {
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return 0;
            long total = 0;
            Stack<KeyValuePair<string, int>> stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(dirPath, 0));
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur.Value > maxDepth) continue;
                try
                {
                    DirectoryInfo di = new DirectoryInfo(cur.Key);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    foreach (FileInfo fi in di.EnumerateFiles())
                    {
                        try
                        {
                            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if (!olderThanLocal.HasValue || fi.LastWriteTime < olderThanLocal.Value)
                                total += fi.Length;
                        }
                        catch { }
                    }
                    foreach (DirectoryInfo sub in di.EnumerateDirectories())
                    {
                        try
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) == 0)
                                stack.Push(new KeyValuePair<string, int>(sub.FullName, cur.Value + 1));
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return total;
        }

        private static DiskScanReport RunDiskSuggestionScan()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string tempRoot = Path.Combine(local, "Temp");
            DateTime now = DateTime.Now;
            DateTime cutoff24h = now.AddHours(-24);

            List<DiskCleanItem> items = new List<DiskCleanItem>();

            List<C1Target> c1Targets = GetC1VsInstallerTargets(tempRoot, cutoff24h);
            long c1Bytes = 0;
            foreach (C1Target target in c1Targets)
            {
                if (target.IsVsUnpack)
                    c1Bytes += MeasureDirSafeBytes(target.Dir.FullName, 10, null);
            }
            int c1Dirs = c1Targets.Count;
            if (c1Bytes >= 20L * 1024 * 1024 || c1Dirs >= 50)
            {
                items.Add(new DiskCleanItem
                {
                    Id = "C1",
                    Title = string.Format("VS 安装器历史临时解压副本与空目录 ({0} 个)", c1Dirs),
                    PathHint = @"AppData\Local\Temp\????????.???",
                    SizeGb = Math.Round(c1Bytes / 1073741824.0, 2),
                    Count = c1Dirs,
                    Recommended = true,
                    Tag = "推荐 · 零副作用",
                    Note = "仅清理超 24 小时的 InstallCleanup 重复解压包与空随机目录，不影响当前 VS"
                });
            }

            Native.SHQUERYRBINFO rb = new Native.SHQUERYRBINFO();
            rb.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
            if (Native.SHQueryRecycleBinW(SystemDriveRoot, ref rb) == 0 && rb.i64Size >= 20L * 1024 * 1024)
            {
                items.Add(new DiskCleanItem
                {
                    Id = "C2",
                    Title = string.Format("{0}系统回收站 ({1} 项)", SystemDriveLabel, rb.i64NumItems),
                    PathHint = SystemDriveRoot + "$Recycle.Bin",
                    SizeGb = Math.Round(rb.i64Size / 1073741824.0, 2),
                    Count = (int)Math.Min(int.MaxValue, rb.i64NumItems),
                    Recommended = true,
                    Tag = "推荐 · 秒清",
                    Note = "已手动删除的文件暂存，清空后无法从回收站还原"
                });
            }

            DateTime cutoff3d = now.AddDays(-3);
            long c3Bytes = 0;
            int c3DirCount = 0;
            foreach (string d in GetC3CrashDumpDirs(local))
            {
                if (Directory.Exists(d))
                {
                    c3Bytes += MeasureDirSafeBytes(d, 4, cutoff3d);
                    c3DirCount++;
                }
            }
            if (c3Bytes >= 20L * 1024 * 1024)
            {
                items.Add(new DiskCleanItem
                {
                    Id = "C3",
                    Title = "Windows 应用崩溃转储与错误报告归档",
                    PathHint = @"Local\CrashDumps + Microsoft\Windows\WER\ReportArchive",
                    SizeGb = Math.Round(c3Bytes / 1073741824.0, 2),
                    Count = Math.Max(1, c3DirCount),
                    Recommended = true,
                    Tag = "推荐 · 零副作用",
                    Note = "仅清理超 3 天的历史崩溃转储（.dmp）与 WER 错误报告归档，不影响当前系统与程序"
                });
            }

            string vsixDir = Path.Combine(roam, "Code", "CachedExtensionVSIXs");
            long c4Bytes = MeasureDirSafeBytes(vsixDir, 2, null);
            if (c4Bytes >= 30L * 1024 * 1024)
            {
                int cnt = Directory.Exists(vsixDir) ? Directory.GetFiles(vsixDir).Length : 0;
                items.Add(new DiskCleanItem
                {
                    Id = "C4",
                    Title = string.Format("VS Code 已装插件离线安装包缓存 ({0} 个)", cnt),
                    PathHint = @"AppData\Roaming\Code\CachedExtensionVSIXs",
                    SizeGb = Math.Round(c4Bytes / 1073741824.0, 2),
                    Count = cnt,
                    Recommended = true,
                    Tag = "推荐 · 不影响插件",
                    Note = "插件安装完毕后留下的 .vsix 安装包备份，不影响现有已装插件与配置"
                });
            }

            List<CleanDirTarget> c5Targets = GetC5UpdaterTargets(roam, tempRoot, now);
            long c5Bytes = 0;
            foreach (CleanDirTarget t in c5Targets)
                c5Bytes += MeasureDirSafeBytes(t.DirPath, 5, t.OlderThanLocal);
            if (c5Bytes >= 30L * 1024 * 1024)
            {
                items.Add(new DiskCleanItem
                {
                    Id = "C5",
                    Title = "已完成应用升级包与过期临时编译残余",
                    PathHint = @"Temp\Roslyn + vscode-stable-* + 过期安全临时子项",
                    SizeGb = Math.Round(c5Bytes / 1073741824.0, 2),
                    Count = Math.Max(1, c5Targets.Count),
                    Recommended = true,
                    Tag = "推荐 · 零副作用",
                    Note = "已安装完毕的旧版本升级缓存、超 14 天 Roslyn 及超 7 天白名单临时目录"
                });
            }

            string[] c6Dirs = GetC6PackageCacheDirs(local);
            long c6Bytes = 0;
            int c6DirCount = 0;
            foreach (string d in c6Dirs)
            {
                if (Directory.Exists(d))
                {
                    c6Bytes += MeasureDirSafeBytes(d, 16, null);
                    c6DirCount++;
                }
            }
            if (c6Bytes >= 50L * 1024 * 1024)
            {
                items.Add(new DiskCleanItem
                {
                    Id = "C6",
                    Title = "前端与 Python 包下载缓存（npm / pip）",
                    PathHint = @"Local\npm-cache\_cacache + _npx + Local\pip\Cache",
                    SizeGb = Math.Round(c6Bytes / 1073741824.0, 2),
                    Count = Math.Max(1, c6DirCount),
                    Recommended = false,
                    Tag = "可选 · 按需清理",
                    Note = "仅清理 npm 与 pip 下载缓存；不碰 pnpm 硬链接 store 与项目 node_modules"
                });
            }

            List<string> matchedBrowsers;
            List<string> c7Dirs = GetC7BrowserCacheDirs(local, out matchedBrowsers);
            long c7Bytes = 0;
            foreach (string d in c7Dirs)
                c7Bytes += MeasureDirSafeBytes(d, 4, null);
            if (c7Bytes >= 50L * 1024 * 1024)
            {
                string browserLabel = matchedBrowsers.Count > 0 ? string.Join(" / ", matchedBrowsers) : "Chromium";
                items.Add(new DiskCleanItem
                {
                    Id = "C7",
                    Title = browserLabel + " 浏览器静态网页与代码缓存",
                    PathHint = @"Edge / Chrome User Data (Default / Profile *)\Cache + Code Cache",
                    SizeGb = Math.Round(c7Bytes / 1073741824.0, 2),
                    Count = Math.Max(1, c7Dirs.Count),
                    Recommended = false,
                    Tag = "可选 · 建议先关浏览器",
                    Note = "不丢失任何密码、Cookie、书签或登录态；仅清理静态网页与脚本缓存"
                });
            }

            foreach (ResolvedCustomCleanDir custom in GetSafeCustomCleanDirs())
            {
                DateTime? cutoff = custom.OlderThanDays > 0 ? (DateTime?)now.AddDays(-custom.OlderThanDays) : null;
                long customBytes = MeasureDirSafeBytes(custom.FullPath, 8, cutoff);
                if (customBytes >= 1024L * 1024L)
                {
                    items.Add(new DiskCleanItem
                    {
                        Id = custom.Id,
                        Title = custom.Title,
                        PathHint = custom.FullPath,
                        SizeGb = Math.Round(customBytes / 1073741824.0, 2),
                        Count = 1,
                        Recommended = false,
                        Tag = "自定义 · 按需清理",
                        Note = custom.Note
                    });
                }
            }

            items = items.OrderByDescending(x => x.Recommended).ThenByDescending(x => x.SizeGb).ToList();

            ulong freeAvail, totalDisk, totalFree;
            Native.GetDiskFreeSpaceExW(SystemDriveRoot, out freeAvail, out totalDisk, out totalFree);
            double cFreeGb = Math.Round(freeAvail / 1073741824.0, 1);
            double cTotalGb = Math.Round(totalDisk / 1073741824.0, 1);

            DiskScanReport rep = new DiskScanReport
            {
                ScannedAt = now.ToString("yyyy-MM-dd HH:mm:ss"),
                CDriveFreeGb = cFreeGb,
                CDriveTotalGb = cTotalGb,
                TotalReclaimGb = Math.Round(items.Sum(i => i.SizeGb), 2),
                RecommendedGb = Math.Round(items.Where(i => i.Recommended).Sum(i => i.SizeGb), 2),
                Items = items,
                ProtectedNotes = new List<string>
                {
                    "已自动保护：.nuget、.cargo 与 pnpm 硬链接依赖缓存（防止多项目重复还原变慢）",
                    "已自动保护：24 小时内活跃临时目录及运行中 IDE 工作区文件",
                    "已自动保护：浏览器密码、Cookie、书签、登录态与即时通讯本地聊天库"
                }
            };

            string jsContent = "window.PCMON_DISK=" + Json.Serialize(rep) + ";\r\n";
            string jsPath = Path.Combine(StateDir, "disk-suggestions.js");
            lock (DiskFileLock)
            {
                string tmp = jsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(tmp, jsContent, new UTF8Encoding(false));
                if (File.Exists(jsPath)) File.Replace(tmp, jsPath, null);
                else File.Move(tmp, jsPath);
            }
            return rep;
        }

        private static void OpenDiskItemFolder(string id)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string tempRoot = Path.Combine(local, "Temp");
            string target = null;
            string code = (id ?? "").Trim().ToUpperInvariant();
            if (code == "C1") target = tempRoot;
            else if (code == "C2") target = "shell:RecycleBinFolder";
            else if (code == "C3") target = GetC3CrashDumpDirs(local).FirstOrDefault(Directory.Exists) ?? Path.Combine(local, "CrashDumps");
            else if (code == "C4") target = Path.Combine(roam, "Code", "CachedExtensionVSIXs");
            else if (code == "C5")
            {
                var c5 = GetC5UpdaterTargets(roam, tempRoot, DateTime.Now).FirstOrDefault();
                target = c5 != null ? c5.DirPath : tempRoot;
            }
            else if (code == "C6") target = GetC6PackageCacheDirs(local).FirstOrDefault(Directory.Exists) ?? Path.Combine(local, "npm-cache");
            else if (code == "C7")
            {
                List<string> ignoredBrowsers;
                string firstCache = GetC7BrowserCacheDirs(local, out ignoredBrowsers).FirstOrDefault();
                target = !string.IsNullOrEmpty(firstCache) ? Directory.GetParent(firstCache).FullName : local;
            }
            else if (code.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
            {
                ResolvedCustomCleanDir custom = GetSafeCustomCleanDirs().FirstOrDefault(x => string.Equals(x.Id, code, StringComparison.OrdinalIgnoreCase));
                if (custom != null) target = custom.FullPath;
            }

            if (!string.IsNullOrEmpty(target))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + target + "\"", UseShellExecute = true });
                }
                catch { }
            }
        }

        private static void ClearReadOnlyAttribute(FileSystemInfo fsi)
        {
            try
            {
                if ((fsi.Attributes & FileAttributes.ReadOnly) != 0)
                {
                    fsi.Attributes = fsi.Attributes & ~FileAttributes.ReadOnly;
                }
            }
            catch { }
        }

        private static void DeleteDirContentsSafe(
            string dirPath,
            DateTime? olderThanLocal,
            ref int deletedFiles,
            ref int skippedCount,
            ref long deletedBytes)
        {
            DeleteDirContentsSafe(dirPath, olderThanLocal, ref deletedFiles, ref skippedCount, ref deletedBytes, null);
        }

        private static void DeleteDirContentsSafe(
            string dirPath,
            DateTime? olderThanLocal,
            ref int deletedFiles,
            ref int skippedCount,
            ref long deletedBytes,
            DiskCleanJobState job)
        {
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return;
            try
            {
                DirectoryInfo di = new DirectoryInfo(dirPath);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) return;

                try
                {
                    foreach (FileInfo fi in di.EnumerateFiles())
                    {
                        try
                        {
                            FileAttributes attrs = fi.Attributes;
                            if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                            if (olderThanLocal.HasValue && fi.LastWriteTime >= olderThanLocal.Value) continue;

                            long fileLen = 0;
                            try { fileLen = fi.Length; } catch { }

                            if ((attrs & FileAttributes.ReadOnly) != 0)
                            {
                                fi.Attributes = attrs & ~FileAttributes.ReadOnly;
                            }
                            fi.Delete();
                            deletedFiles++;
                            deletedBytes += fileLen;
                            if (job != null) job.RecordDeleted(1, fileLen);
                        }
                        catch (IOException)
                        {
                            skippedCount++;
                            if (job != null) job.RecordSkipped(1);
                        }
                        catch (UnauthorizedAccessException)
                        {
                            skippedCount++;
                            if (job != null) job.RecordSkipped(1);
                        }
                        catch
                        {
                            skippedCount++;
                            if (job != null) job.RecordSkipped(1);
                        }
                    }
                }
                catch (IOException)
                {
                    skippedCount++;
                    if (job != null) job.RecordSkipped(1);
                }
                catch (UnauthorizedAccessException)
                {
                    skippedCount++;
                    if (job != null) job.RecordSkipped(1);
                }
                catch { }

                try
                {
                    foreach (DirectoryInfo sub in di.EnumerateDirectories())
                    {
                        try
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            bool subOldEnough = !olderThanLocal.HasValue || sub.LastWriteTime < olderThanLocal.Value;
                            int beforeSubDeleted = deletedFiles;

                            DeleteDirContentsSafe(sub.FullName, olderThanLocal, ref deletedFiles, ref skippedCount, ref deletedBytes, job);

                            if (subOldEnough || deletedFiles > beforeSubDeleted)
                            {
                                try
                                {
                                    if (!Directory.EnumerateFileSystemEntries(sub.FullName).Any())
                                    {
                                        ClearReadOnlyAttribute(sub);
                                        sub.Delete(false);
                                    }
                                }
                                catch { }
                            }
                        }
                        catch (IOException)
                        {
                            skippedCount++;
                            if (job != null) job.RecordSkipped(1);
                        }
                        catch (UnauthorizedAccessException)
                        {
                            skippedCount++;
                            if (job != null) job.RecordSkipped(1);
                        }
                        catch { }
                    }
                }
                catch (IOException)
                {
                    skippedCount++;
                    if (job != null) job.RecordSkipped(1);
                }
                catch (UnauthorizedAccessException)
                {
                    skippedCount++;
                    if (job != null) job.RecordSkipped(1);
                }
                catch { }
            }
            catch (IOException)
            {
                skippedCount++;
                if (job != null) job.RecordSkipped(1);
            }
            catch (UnauthorizedAccessException)
            {
                skippedCount++;
                if (job != null) job.RecordSkipped(1);
            }
            catch { }
        }

        private static List<string> ParseValidDiskCleanIds(string[] rawIds)
        {
            HashSet<string> customIds = new HashSet<string>(
                GetSafeCustomCleanDirs().Select(c => c.Id),
                StringComparer.OrdinalIgnoreCase);
            HashSet<string> selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rawIds != null)
            {
                foreach (string r in rawIds)
                {
                    string clean = (r ?? "").Trim().ToUpperInvariant();
                    if ((clean.Length == 2 && clean[0] == 'C' && clean[1] >= '1' && clean[1] <= '7')
                        || customIds.Contains(clean))
                        selected.Add(clean);
                }
            }
            return selected.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static object BuildCleanJobStatusPayload(DiskCleanJobState job)
        {
            lock (CleanJobLock)
            {
                DiskCleanJobState j = job ?? CurrentCleanJob;
                if (j == null)
                {
                    return new
                    {
                        ok = true,
                        running = false,
                        jobId = "",
                        phase = "idle",
                        currentItem = "",
                        elapsedSec = 0.0,
                        deletedFiles = 0,
                        skippedCount = 0,
                        deletedBytes = 0L,
                        deletedGb = 0.0,
                        freedGb = 0.0,
                        cFreeGb = 0.0,
                        error = "",
                        disk = (DiskScanReport)null
                    };
                }
                long delBytes = j.DeletedBytes;
                double delGb = Math.Round(delBytes / 1073741824.0, 2);
                return new
                {
                    ok = true,
                    running = j.Running,
                    jobId = j.JobId ?? "",
                    phase = j.Phase ?? "idle",
                    currentItem = j.CurrentItem ?? "",
                    elapsedSec = j.ElapsedSec,
                    deletedFiles = j.DeletedFiles,
                    skippedCount = j.SkippedCount,
                    deletedBytes = delBytes,
                    deletedGb = delGb,
                    freedGb = j.FreedGb,
                    cFreeGb = j.CFreeGb,
                    error = j.Error ?? "",
                    disk = (!j.Running && j.Phase == "done") ? j.Disk : null
                };
            }
        }

        private static object StartOrReuseDiskCleanJob(List<string> selected, out DiskCleanJobState job, out bool alreadyRunning)
        {
            lock (CleanJobLock)
            {
                if (CurrentCleanJob != null && CurrentCleanJob.Running)
                {
                    job = CurrentCleanJob;
                    alreadyRunning = true;
                    return BuildCleanJobStatusPayload(job);
                }

                job = new DiskCleanJobState
                {
                    JobId = "clean-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6),
                    Running = true,
                    Phase = "deleting",
                    CurrentItem = selected.Count > 0 ? selected[0] : "",
                    SelectedIds = new List<string>(selected),
                    StartedUtc = DateTime.UtcNow,
                    FinishedUtc = null,
                    FreedGb = 0,
                    DeletedGb = 0,
                    CFreeGb = 0,
                    Error = "",
                    Disk = null
                };
                CurrentCleanJob = job;
                alreadyRunning = false;
                object snapshot = BuildCleanJobStatusPayload(job);

                DiskCleanJobState capturedJob = job;
                Thread worker = new Thread(() => RunDiskCleanupJobAsync(capturedJob));
                worker.IsBackground = true;
                worker.Start();
                return snapshot;
            }
        }

        private static void RunDiskCleanupJobAsync(DiskCleanJobState job)
        {
            lock (CleanLock)
            {
                try
                {
                    int deletedFiles = 0;
                    int skippedCount = 0;
                    long deletedBytes = 0;

                    ulong beforeFree, totalDisk, totalFree;
                    Native.GetDiskFreeSpaceExW(SystemDriveRoot, out beforeFree, out totalDisk, out totalFree);

                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string tempRoot = Path.Combine(local, "Temp");
                    DateTime now = DateTime.Now;

                    foreach (string itemId in job.SelectedIds)
                    {
                        lock (CleanJobLock) { job.CurrentItem = itemId; }
                        ExecuteSingleDiskCleanItem(itemId, local, roam, tempRoot, now, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
                    }

                    ulong afterFree;
                    Native.GetDiskFreeSpaceExW(SystemDriveRoot, out afterFree, out totalDisk, out totalFree);
                    double freedGb = afterFree > beforeFree ? Math.Round((afterFree - beforeFree) / 1073741824.0, 2) : 0;
                    double afterFreeGb = Math.Round(afterFree / 1073741824.0, 1);
                    double deletedGb = Math.Round(job.DeletedBytes / 1073741824.0, 2);

                    lock (CleanJobLock)
                    {
                        job.Phase = "rescanning";
                        job.CurrentItem = "";
                        job.FreedGb = freedGb;
                        job.DeletedGb = deletedGb;
                        job.CFreeGb = afterFreeGb;
                    }

                    DiskScanReport updated = RunDiskSuggestionScan();
                    ExecuteSampleCycle(false);
                    SignalDaemonSample();

                    int finalDeletedFiles = job.DeletedFiles;
                    int finalSkippedCount = job.SkippedCount;
                    double finalFreeGb = updated != null ? updated.CDriveFreeGb : afterFreeGb;
                    string skipNote = finalSkippedCount > 0
                        ? string.Format(CultureInfo.InvariantCulture, "，另有 {0} 个占用文件已跳过", finalSkippedCount)
                        : "";
                    string summary = string.Format(CultureInfo.InvariantCulture,
                        "已执行勾选清理 ({0})，删除 {1} 个文件 ({2:0.00} GB)，整盘实测释放 {3:0.00} GB{4}，{5}可用空间 {6:0.0} GB。",
                        string.Join(",", job.SelectedIds), finalDeletedFiles, deletedGb, freedGb, skipNote, SystemDriveLabel, finalFreeGb);
                    AppendEvent(DateTime.Now, "action", SystemDriveLabel + "看板自助勾选清理", summary);
                    ShowSilentReceiptToast("pcmon-disk", "✅ " + SystemDriveLabel + "清理已完成", summary);
                    Native.TrimOwnMemory();

                    lock (CleanJobLock)
                    {
                        job.FreedGb = freedGb;
                        job.DeletedGb = deletedGb;
                        job.CFreeGb = finalFreeGb;
                        job.Disk = updated;
                        job.FinishedUtc = DateTime.UtcNow;
                        job.Phase = "done";
                        job.Running = false;
                    }
                }
                catch (Exception ex)
                {
                    LogError("AsyncDiskClean", ex);
                    lock (CleanJobLock)
                    {
                        job.Error = ex.Message;
                        job.FinishedUtc = DateTime.UtcNow;
                        job.Phase = "error";
                        job.Running = false;
                    }
                }
            }
        }

        private static void ExecuteSingleDiskCleanItem(
            string itemId,
            string local,
            string roam,
            string tempRoot,
            DateTime now,
            ref int deletedFiles,
            ref int skippedCount,
            ref long deletedBytes,
            DiskCleanJobState job)
        {
            if (itemId == "C1")
            {
                foreach (C1Target target in GetC1VsInstallerTargets(tempRoot, now.AddHours(-24)))
                {
                    try
                    {
                        if (target.IsVsUnpack)
                            DeleteDirContentsSafe(target.Dir.FullName, null, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
                        if (!Directory.EnumerateFileSystemEntries(target.Dir.FullName).Any())
                        {
                            ClearReadOnlyAttribute(target.Dir);
                            target.Dir.Delete(false);
                        }
                    }
                    catch { }
                }
            }
            else if (itemId == "C2")
            {
                try
                {
                    Native.SHQUERYRBINFO rbBefore = new Native.SHQUERYRBINFO();
                    rbBefore.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
                    bool hasBefore = Native.SHQueryRecycleBinW(SystemDriveRoot, ref rbBefore) == 0;
                    Native.SHEmptyRecycleBinW(IntPtr.Zero, SystemDriveRoot, 0x00000007);
                    if (hasBefore && rbBefore.i64NumItems > 0)
                    {
                        Native.SHQUERYRBINFO rbAfter = new Native.SHQUERYRBINFO();
                        rbAfter.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
                        if (Native.SHQueryRecycleBinW(SystemDriveRoot, ref rbAfter) == 0)
                        {
                            long removedItems = Math.Max(0, rbBefore.i64NumItems - rbAfter.i64NumItems);
                            long removedSize = Math.Max(0, rbBefore.i64Size - rbAfter.i64Size);
                            int addFiles = (int)Math.Min(int.MaxValue - deletedFiles, removedItems);
                            deletedFiles += addFiles;
                            deletedBytes += removedSize;
                            if (job != null) job.RecordDeleted(addFiles, removedSize);
                            if (rbAfter.i64NumItems > 0)
                            {
                                int addSkipped = (int)Math.Min(int.MaxValue - skippedCount, rbAfter.i64NumItems);
                                skippedCount += addSkipped;
                                if (job != null) job.RecordSkipped(addSkipped);
                            }
                        }
                    }
                }
                catch { }
            }
            else if (itemId == "C3")
            {
                DateTime cutoff3d = now.AddDays(-3);
                foreach (string d in GetC3CrashDumpDirs(local))
                    DeleteDirContentsSafe(d, cutoff3d, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
            }
            else if (itemId == "C4")
            {
                DeleteDirContentsSafe(Path.Combine(roam, "Code", "CachedExtensionVSIXs"), null, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
            }
            else if (itemId == "C5")
            {
                foreach (CleanDirTarget t in GetC5UpdaterTargets(roam, tempRoot, now))
                {
                    DeleteDirContentsSafe(t.DirPath, t.OlderThanLocal, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
                    if (t.DeleteEmptyRoot && Directory.Exists(t.DirPath))
                    {
                        try
                        {
                            if (!Directory.EnumerateFileSystemEntries(t.DirPath).Any())
                            {
                                ClearReadOnlyAttribute(new DirectoryInfo(t.DirPath));
                                Directory.Delete(t.DirPath, false);
                            }
                        }
                        catch { }
                    }
                }
            }
            else if (itemId == "C6")
            {
                foreach (string d in GetC6PackageCacheDirs(local))
                    DeleteDirContentsSafe(d, null, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
            }
            else if (itemId == "C7")
            {
                List<string> ignoredBrowsers;
                foreach (string d in GetC7BrowserCacheDirs(local, out ignoredBrowsers))
                    DeleteDirContentsSafe(d, null, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
            }
            else if (itemId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
            {
                ResolvedCustomCleanDir custom = GetSafeCustomCleanDirs().FirstOrDefault(x => string.Equals(x.Id, itemId, StringComparison.OrdinalIgnoreCase));
                if (custom != null)
                {
                    DateTime? cutoff = custom.OlderThanDays > 0 ? (DateTime?)now.AddDays(-custom.OlderThanDays) : null;
                    DeleteDirContentsSafe(custom.FullPath, cutoff, ref deletedFiles, ref skippedCount, ref deletedBytes, job);
                }
            }
        }

        private static double EstimateTopLevelTempGb()
        {
            long bytes = 0;
            try
            {
                DirectoryInfo di = new DirectoryInfo(Path.GetTempPath());
                DateTime cutoff = DateTime.Now.AddDays(-7);
                foreach (FileInfo fi in di.EnumerateFiles())
                {
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (fi.LastWriteTime < cutoff) bytes += fi.Length;
                }
                foreach (DirectoryInfo sub in di.EnumerateDirectories())
                {
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (IsSafeTempPrefix(sub.Name) && sub.LastWriteTime < cutoff)
                    {
                        foreach (FileInfo sfi in sub.EnumerateFiles("*", SearchOption.TopDirectoryOnly))
                            bytes += sfi.Length;
                    }
                }
            }
            catch { }
            return Math.Round(bytes / 1073741824.0, 2);
        }

        private static double ExecuteSafeTempCleanup()
        {
            long freed = 0;
            try
            {
                DirectoryInfo di = new DirectoryInfo(Path.GetTempPath());
                DateTime cutoff = DateTime.Now.AddDays(-7);
                foreach (FileInfo fi in di.EnumerateFiles())
                {
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (fi.LastWriteTime >= cutoff) continue;
                    string ext = (fi.Extension ?? "").ToLowerInvariant();
                    if (ext == ".tmp" || ext == ".log" || ext == ".dmp" || ext == ".etl" || IsSafeTempPrefix(fi.Name))
                    {
                        try
                        {
                            long len = fi.Length;
                            fi.Delete();
                            freed += len;
                        }
                        catch { }
                    }
                }
                foreach (DirectoryInfo sub in di.EnumerateDirectories())
                {
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (!IsSafeTempPrefix(sub.Name) || sub.LastWriteTime >= cutoff) continue;
                    try
                    {
                        long dirBytes = 0;
                        foreach (FileInfo sfi in sub.EnumerateFiles("*", SearchOption.TopDirectoryOnly))
                            dirBytes += sfi.Length;
                        sub.Delete(true);
                        freed += dirBytes;
                    }
                    catch { }
                }
            }
            catch { }
            return Math.Round(freed / 1073741824.0, 2);
        }

        private static bool IsSafeTempPrefix(string name)
        {
            if (string.IsNullOrEmpty(name) || Config.SafeTempSubfolders == null) return false;
            foreach (string p in Config.SafeTempSubfolders)
            {
                if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void CheckToastEscalations(DateTime nowUtc, double liveCommitPct, double liveCommitGb, double cFreeGb)
        {
            string path = Path.Combine(StateDir, "pending-alerts.json");
            List<AlertRecord> list = LoadPendingAlerts();
            long nowUnix = ToUnixSeconds(nowUtc);
            bool changed = false;

            foreach (AlertRecord a in list)
            {
                if (a.Status != "pending" || a.FeishuSent) continue;
                if ((nowUnix - a.CreatedUnix) >= (Config.ToastEscalateMinutes * 60))
                {
                    // Auto-cancel escalation if watermark already recovered naturally!
                    if (a.Category == "commit" && liveCommitPct < Config.Thresholds.CommitRecoverPct)
                    {
                        a.Status = "resolved";
                        a.ResolutionNote = "超时前水位已自行恢复安全区";
                        changed = true;
                        continue;
                    }
                    if (SendRemoteAlert(a, true))
                        a.FeishuSent = true;
                    changed = true;
                }
            }
            if (changed) SaveJson(path, list);
        }

        private static bool SendRemoteAlert(AlertRecord alert, bool isEscalated)
        {
            if (HasOrcaIntegration)
                return SendFeishuAlertCard(alert, isEscalated);
            if (IsValidWebhookUrl(Config.WebhookUrl))
                return PostWebhookAlert(alert, isEscalated);
            return false;
        }

        private static bool PostWebhookAlert(AlertRecord alert, bool isEscalated)
        {
            try
            {
                string rawUrl = (Config.WebhookUrl ?? "").Trim();
                Uri uri;
                if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out uri))
                    return false;

                const SecurityProtocolType tls12Protocol = (SecurityProtocolType)3072;
                ServicePointManager.SecurityProtocol |= tls12Protocol;

                StringBuilder textSb = new StringBuilder();
                textSb.AppendLine(string.Format("{0} [{1}]{2}", alert.Title, alert.Id, isEscalated ? "（桌面弹窗 10 分钟未点自动转达）" : ""));
                if (!string.IsNullOrEmpty(alert.Line1)) textSb.AppendLine(alert.Line1);
                if (!string.IsNullOrEmpty(alert.Line2)) textSb.AppendLine(alert.Line2);
                if (!string.IsNullOrEmpty(alert.Line3)) textSb.Append(alert.Line3);
                string plainText = textSb.ToString().Trim();

                string host = (uri.Host ?? "").ToLowerInvariant();
                string jsonBody;
                if (host.EndsWith("open.feishu.cn", StringComparison.Ordinal) || host.EndsWith("open.larksuite.com", StringComparison.Ordinal))
                {
                    jsonBody = Json.Serialize(new Dictionary<string, object>
                    {
                        { "msg_type", "text" },
                        { "content", new Dictionary<string, object> { { "text", plainText } } }
                    });
                }
                else if (host.EndsWith("qyapi.weixin.qq.com", StringComparison.Ordinal) || host.EndsWith("oapi.dingtalk.com", StringComparison.Ordinal))
                {
                    jsonBody = Json.Serialize(new Dictionary<string, object>
                    {
                        { "msgtype", "text" },
                        { "text", new Dictionary<string, object> { { "content", plainText } } }
                    });
                }
                else
                {
                    jsonBody = Json.Serialize(new Dictionary<string, object>
                    {
                        { "event", "pcmon_alert" },
                        { "severity", alert.Severity ?? "info" },
                        { "category", alert.Category ?? "general" },
                        { "title", alert.Title ?? "" },
                        { "line1", alert.Line1 ?? "" },
                        { "line2", alert.Line2 ?? "" },
                        { "timestamp", alert.CreatedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }
                    });
                }

                byte[] payloadBytes = Encoding.UTF8.GetBytes(jsonBody);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(uri);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.ContentLength = payloadBytes.Length;

                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(payloadBytes, 0, payloadBytes.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int statusCode = (int)resp.StatusCode;
                    using (Stream respStream = resp.GetResponseStream())
                    {
                        if (respStream != null)
                        {
                            byte[] sink = new byte[512];
                            while (respStream.Read(sink, 0, sink.Length) > 0) { }
                        }
                    }
                    return statusCode >= 200 && statusCode <= 299;
                }
            }
            catch (Exception ex)
            {
                LogError("PostWebhook", ex);
                return false;
            }
        }

        private static bool SendFeishuAlertCard(AlertRecord alert, bool isEscalated)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Format("{0} [{1}]{2}", alert.Title, alert.Id, isEscalated ? "（桌面弹窗 10 分钟未点自动转达）" : ""));
            sb.AppendLine(alert.Line1);
            sb.AppendLine(alert.Line2);
            sb.AppendLine(alert.Line3);
            sb.AppendLine("---");
            if (alert.Options != null)
            {
                foreach (AlertOption opt in alert.Options)
                {
                    sb.AppendLine(string.Format("回复 {0} ：{1}", opt.Code, opt.Description));
                }
            }
            sb.AppendFormat("（也可直接回复自然语言指令，由 {0} 核对进程创建时间后执行）", Config.BotName);
            return PostToOwnerFeishu(sb.ToString());
        }

        private static bool PostToOwnerFeishu(string text)
        {
            if (!HasOrcaIntegration) return false;
            try
            {
                string tmpFile = Path.Combine(StateDir, "feishu-msg-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(tmpFile, text, new UTF8Encoding(false));
                try
                {
                    int exitCode = RunHiddenProcess(Config.OrcaCliPath,
                        string.Format("bot post --to owner --bot \"{0}\" --text-file \"{1}\"", Config.BotName, tmpFile),
                        15000);
                    return exitCode == 0;
                }
                finally
                {
                    try { File.Delete(tmpFile); } catch { }
                }
            }
            catch (Exception ex)
            {
                LogError("PostFeishu", ex);
                return false;
            }
        }

        private static void TriggerOnDemandAiDiagnosis(AlertRecord alert)
        {
            if (!HasOrcaIntegration) return;
            try
            {
                string fpRaw = alert.Category + "|" + alert.Line2;
                string fpHash = ComputeSha256(fpRaw).Substring(0, 16);
                string fpPath = Path.Combine(StateDir, "ai-fingerprints.json");
                Dictionary<string, long> fpCache = LoadJsonOrDefault(fpPath, new Dictionary<string, long>());
                long nowUnix = ToUnixSeconds(DateTime.UtcNow);
                long prevTs;
                if (fpCache.TryGetValue(fpHash, out prevTs) && (nowUnix - prevTs) < (Config.AiFingerprintHours * 3600))
                {
                    ShowSilentReceiptToast(alert.ToastTag, "ℹ️ 近期已有相同诊断", "6 小时内已对该同类现场做过 AI 归因，直接查看看板或飞书记录即可（已省去重复 Token）。");
                    return;
                }
                fpCache[fpHash] = nowUnix;
                SaveJson(fpPath, fpCache);

                int dummy;
                List<ProcSnap> top5 = QueryAllProcesses(0.1, out dummy)
                    .Where(p => p.Pid > 4)
                    .OrderByDescending(p => p.CommitBytes)
                    .Take(5)
                    .ToList();

                var brief = new
                {
                    AlertId = alert.Id,
                    Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    Category = alert.Category,
                    Summary = alert.Line1 + " | " + alert.Line2,
                    Top5Processes = top5.Select(p => new
                    {
                        p.Pid,
                        p.Name,
                        CommitGb = Math.Round(p.CommitBytes / 1073741824.0, 2),
                        WsGb = Math.Round(p.WorkingSet / 1073741824.0, 2),
                        p.CpuPct,
                        p.IdleMinutes
                    }).ToList()
                };
                string briefPath = Path.Combine(StateDir, "incident-brief.json");
                SaveJson(briefPath, brief);

                string fireTime = DateTimeOffset.Now.AddSeconds(10).ToString("yyyy-MM-ddTHH:mm:sszzz");
                string prompt = string.Format(
                    "读取 {0} 微快照（严禁跑全盘扫描命令），用不超过120字给出根因判断及是否建议执行告警单 {1} 的 #1 操作，并通过 orca bot post --to owner 发给主人。",
                    briefPath, alert.Id);
                string args = string.Format(
                    "automations create --name \"pcmon-ai-{0}\" --bot \"{1}\" --runs-in new --results-to none --once --by \"{2}\" --prompt \"{3}\"",
                    alert.Id, Config.BotName, fireTime, prompt.Replace("\"", "'"));
                RunHiddenProcess(Config.OrcaCliPath, args, 12000);
            }
            catch (Exception ex)
            {
                LogError("TriggerAiDiagnosis", ex);
            }
        }

        private static void CheckKernelStallEvents(DateTime nowUtc)
        {
            try
            {
                DateTime sinceUtc = LastEventLogCheckUtc;
                LastEventLogCheckUtc = nowUtc;
                string iso = sinceUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

                // EventID 2004: Microsoft-Windows-Resource-Exhaustion-Detector
                string qSys = string.Format("*[System[(EventID=2004) and TimeCreated[@SystemTime >= '{0}']]]", iso);
                using (EventLogReader reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, qSys)))
                {
                    EventRecord ev;
                    while ((ev = reader.ReadEvent()) != null)
                    {
                        using (ev)
                        {
                            string desc = SafeSingleLine(ev.FormatDescription() ?? "检测到系统虚拟内存瞬时耗尽事件 (EventID 2004)", 180);
                            AppendEvent((ev.TimeCreated ?? DateTime.Now).ToLocalTime(), "critical", "内核虚拟内存耗尽抓拍 (EventID 2004)", desc);
                        }
                    }
                }

                // EventID 1002: Application Hang
                string qApp = string.Format("*[System[(EventID=1002) and TimeCreated[@SystemTime >= '{0}']]]", iso);
                using (EventLogReader reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, qApp)))
                {
                    EventRecord ev;
                    while ((ev = reader.ReadEvent()) != null)
                    {
                        using (ev)
                        {
                            string desc = SafeSingleLine(ev.FormatDescription() ?? "检测到程序界面无响应挂起 (EventID 1002)", 180);
                            AppendEvent((ev.TimeCreated ?? DateTime.Now).ToLocalTime(), "warn", "程序瞬时卡死无响应抓拍 (EventID 1002)", desc);
                        }
                    }
                }
            }
            catch { }
        }

        private static void MaybeRotateMonthlyShard(DateTime nowLocal)
        {
            string stampFile = Path.Combine(StateDir, "shard-month.txt");
            string curMonth = nowLocal.ToString("yyyy-MM");
            string savedMonth = File.Exists(stampFile) ? File.ReadAllText(stampFile).Trim() : "";
            if (string.IsNullOrEmpty(savedMonth))
            {
                File.WriteAllText(stampFile, curMonth);
                return;
            }
            if (savedMonth != curMonth)
            {
                string prev = Path.Combine(DataDir, "samples-prev.js");
                string curr = Path.Combine(DataDir, "samples-curr.js");
                if (File.Exists(curr))
                {
                    File.Copy(curr, prev, true);
                    File.WriteAllText(curr, "", Encoding.UTF8);
                }
                File.WriteAllText(stampFile, curMonth);
            }
        }

        private static void AppendEvent(DateTime localTime, string level, string title, string detail)
        {
            var evtObj = new
            {
                ts = localTime.ToString("MM-dd HH:mm:ss"),
                lvl = level,
                title = title,
                detail = detail
            };
            string line = "PCMON_EVT.push(" + Json.Serialize(evtObj) + ");\r\n";
            File.AppendAllText(Path.Combine(DataDir, "events-curr.js"), line, Encoding.UTF8);
        }

        private static void WriteLiveStatus(
            DateTime nowLocal, double cpuPct,
            double physUsedGb, double physTotalGb, double physPct,
            double commitTotalGb, double commitLimitGb, double commitPct,
            double vramUsedGb, double vramTotalGb, double vramPct,
            double cFreeGb, double cTotalGb, string cpuLabel, string gpuName,
            int procCount, bool isLocked, double userIdleMin, int quns,
            List<ProcSnap> topProcs)
        {
            long nowUnix = ToUnixSeconds(DateTime.UtcNow);
            long muteUntil = ReadMuteUntilUnix();
            bool isMuted = muteUntil > nowUnix;
            double effectiveDiskWarnGb = GetEffectiveDiskWarnGb(cTotalGb);
            double effectiveDiskCriticalGb = GetEffectiveDiskCriticalGb(cTotalGb);
            bool isSharedVramOnly = (vramTotalGb <= 0.25);
            int activePort = ReadActivePort();

            var status = new
            {
                UpdatedAt = nowLocal.ToString("yyyy-MM-dd HH:mm:ss"),
                DaemonPid = Process.GetCurrentProcess().Id,
                CpuLabel = cpuLabel,
                GpuName = gpuName,
                CpuPct = cpuPct,
                PhysUsedGb = physUsedGb,
                PhysTotalGb = physTotalGb,
                PhysPct = physPct,
                CommitUsedGb = commitTotalGb,
                CommitLimitGb = commitLimitGb,
                CommitPct = commitPct,
                VramUsedGb = vramUsedGb,
                VramTotalGb = vramTotalGb,
                VramPct = vramPct,
                CDriveFreeGb = cFreeGb,
                CDriveTotalGb = cTotalGb,
                ProcessCount = procCount,
                IsLocked = isLocked,
                UserIdleMinutes = userIdleMin,
                NotificationState = quns,
                MuteUntil = isMuted
                    ? DateTimeOffset.FromUnixTimeSeconds(muteUntil).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                    : null,
                Thresholds = new
                {
                    CommitWarnPct = Config.Thresholds.CommitWarnPct,
                    CommitCriticalPct = Config.Thresholds.CommitCriticalPct,
                    PhysRamWarnPct = Config.Thresholds.PhysRamWarnPct,
                    PhysRamCriticalPct = Config.Thresholds.PhysRamCriticalPct,
                    CpuTotalWarnPct = Config.Thresholds.CpuTotalWarnPct,
                    CpuTotalCriticalPct = Config.Thresholds.CpuTotalCriticalPct,
                    VramWarnPct = Config.Thresholds.VramWarnPct,
                    VramCriticalPct = Config.Thresholds.VramCriticalPct,
                    DiskWarnGb = effectiveDiskWarnGb,
                    DiskCriticalGb = effectiveDiskCriticalGb
                },
                Capabilities = new
                {
                    HasOrcaBot = HasOrcaIntegration,
                    BotName = HasOrcaIntegration ? Config.BotName : "",
                    HasWebhook = IsValidWebhookUrl(Config.WebhookUrl),
                    HasHybridCores = HasHybridCores,
                    IsSharedVramOnly = isSharedVramOnly,
                    SystemDriveLabel = SystemDriveLabel,
                    ActivePort = activePort
                },
                TopCommitProcesses = topProcs.Select(p => new
                {
                    p.Pid,
                    p.Name,
                    CommitGb = Math.Round(p.CommitBytes / 1073741824.0, 2),
                    WorkingSetGb = Math.Round(p.WorkingSet / 1073741824.0, 2),
                    p.CpuPct
                }).ToList()
            };
            LastStatusSnapshot = status;
            SaveJson(Path.Combine(StateDir, "status.json"), status);

            TrayApplicationContext tray = ActiveTray;
            if (tray != null)
            {
                TrayHealthState trayState = TrayHealthState.Normal;
                if (commitPct >= Config.Thresholds.CommitCriticalPct
                    || cFreeGb < effectiveDiskCriticalGb
                    || physPct >= Config.Thresholds.PhysRamCriticalPct
                    || cpuPct >= Config.Thresholds.CpuTotalCriticalPct
                    || (!isSharedVramOnly && vramPct >= Config.Thresholds.VramCriticalPct))
                    trayState = TrayHealthState.Critical;
                else if (commitPct >= Config.Thresholds.CommitWarnPct
                    || physPct >= Config.Thresholds.PhysRamWarnPct
                    || cFreeGb < effectiveDiskWarnGb
                    || cpuPct >= Config.Thresholds.CpuTotalWarnPct
                    || (!isSharedVramOnly && vramPct >= Config.Thresholds.VramWarnPct))
                    trayState = TrayHealthState.Warn;
                else if (isMuted)
                    trayState = TrayHealthState.Muted;

                string tip = string.Format(
                    CultureInfo.InvariantCulture,
                    "PcMonitor · Commit {0:0.#}% · RAM {1:0.#}% · {2} {3:0.#}G{4}",
                    commitPct, physPct, SystemDriveLabel.Replace(" ", ""), cFreeGb, isMuted ? " [免打扰]" : "");
                tray.UpdateSummary(trayState, tip);
            }
            // Write JS state wrapper so dashboard.html under file:// reads live status, throttles & alerts without CORS!
            List<ThrottleEntry> ledger = LoadJsonOrDefault(Path.Combine(StateDir, "throttle-ledger.json"), new List<ThrottleEntry>());
            List<AlertRecord> alerts = LoadPendingAlerts();
            StringBuilder js = new StringBuilder();
            js.Append("window.PCMON_STATUS=").Append(Json.Serialize(status)).Append(";\r\n");
            js.Append("window.PCMON_LEDGER=").Append(Json.Serialize(ledger)).Append(";\r\n");
            js.Append("window.PCMON_ALERTS=").Append(Json.Serialize(alerts)).Append(";\r\n");
            string jsPath = Path.Combine(StateDir, "latest-status.js");
            string jsTmp = jsPath + ".tmp";
            File.WriteAllText(jsTmp, js.ToString(), new UTF8Encoding(false));
            if (File.Exists(jsPath)) File.Delete(jsPath);
            File.Move(jsTmp, jsPath);
        }

        private static int HandleMute(string arg)
        {
            string s = (arg ?? "1h").Trim().ToLowerInvariant();
            string path = Path.Combine(StateDir, "mute.txt");
            if (s == "off" || s == "0")
            {
                if (File.Exists(path)) File.Delete(path);
                SignalDaemonSample();
                WriteCliResult("已关闭专注免打扰模式，恢复正常分级提醒。");
                return 0;
            }
            int mins = 60;
            if (s.EndsWith("h"))
            {
                int h;
                if (int.TryParse(s.Substring(0, s.Length - 1), out h)) mins = h * 60;
            }
            else if (s.EndsWith("m"))
            {
                int.TryParse(s.Substring(0, s.Length - 1), out mins);
            }
            else
            {
                int.TryParse(s, out mins);
            }
            mins = Math.Max(5, Math.Min(720, mins));
            DateTimeOffset until = DateTimeOffset.UtcNow.AddMinutes(mins);
            File.WriteAllText(path, until.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            AppendEvent(DateTime.Now, "info", "开启专注/编译免打扰", string.Format(CultureInfo.InvariantCulture, "免打扰 {0} 分钟（仅保留 ≥{1:0.#}% 紧急救命线）", mins, Config.Thresholds.CommitCriticalPct));
            SignalDaemonSample();
            WriteCliResult(string.Format(CultureInfo.InvariantCulture, "已开启专注免打扰 {0} 分钟（至 {1}，仅保留 ≥{2:0.#}% 救命红线）。", mins, until.ToLocalTime().ToString("HH:mm"), Config.Thresholds.CommitCriticalPct));
            return 0;
        }

        private static long ReadMuteUntilUnix()
        {
            string path = Path.Combine(StateDir, "mute.txt");
            if (!File.Exists(path)) return 0;
            long v;
            return long.TryParse(File.ReadAllText(path).Trim(), out v) ? v : 0;
        }

        private static bool IsMuteActive(long nowUnix)
        {
            return ReadMuteUntilUnix() > nowUnix;
        }

        private static bool IsInCooldown(string category, string severity, double commitGb, double commitDeltaGb, double effectiveCommitSpikeGb, long nowUnix)
        {
            if (category == "disk")
            {
                List<CooldownEntry> cds = LoadJsonOrDefault(Path.Combine(StateDir, "alert-cache.json"), new List<CooldownEntry>());
                CooldownEntry d = cds.FirstOrDefault(x => x.Category == "disk");
                if (d == null || nowUnix >= d.UntilUnix) return false;
                if (severity == "critical" && d.Severity != "critical") return false;
                return true;
            }

            List<CooldownEntry> list = LoadJsonOrDefault(Path.Combine(StateDir, "alert-cache.json"), new List<CooldownEntry>());
            CooldownEntry entry = list.FirstOrDefault(x => x.Category == category);
            if (entry == null || nowUnix >= entry.UntilUnix) return false;

            if (severity == "critical" && entry.Severity != "critical") return false;
            if ((commitGb - entry.LastCommitGb) >= effectiveCommitSpikeGb || commitDeltaGb >= effectiveCommitSpikeGb)
                return false;

            return true;
        }

        private static void RecordCooldown(string category, string severity, double commitGb, long nowUnix)
        {
            string path = Path.Combine(StateDir, "alert-cache.json");
            List<CooldownEntry> list = LoadJsonOrDefault(path, new List<CooldownEntry>());
            list.RemoveAll(x => x.Category == category);
            int mins = category == "disk" ? Config.DiskAlertCooldownMinutes : Config.CooldownMinutes;
            list.Add(new CooldownEntry
            {
                Category = category,
                Severity = severity,
                LastCommitGb = commitGb,
                UntilUnix = nowUnix + (mins * 60L)
            });
            SaveJson(path, list);
        }

        private static List<AlertRecord> LoadPendingAlerts()
        {
            return LoadJsonOrDefault(Path.Combine(StateDir, "pending-alerts.json"), new List<AlertRecord>());
        }

        private static AlertRecord FindAlert(string id)
        {
            return LoadPendingAlerts().FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        private static void SavePendingAlert(AlertRecord alert)
        {
            List<AlertRecord> list = LoadPendingAlerts();
            // Supersede older pending alerts of the same category to avoid ambiguous #1 replies!
            foreach (AlertRecord old in list)
            {
                if (old.Status == "pending" && old.Category == alert.Category)
                {
                    old.Status = "superseded";
                    old.ResolutionNote = "已被最新现场单 " + alert.Id + " 覆盖刷新";
                }
            }
            list.Add(alert);
            if (list.Count > 50)
                list = list.Skip(list.Count - 50).ToList();
            SaveJson(Path.Combine(StateDir, "pending-alerts.json"), list);
        }

        private static void UpdatePendingAlert(AlertRecord updated)
        {
            List<AlertRecord> list = LoadPendingAlerts();
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == updated.Id)
                {
                    list[i] = updated;
                    break;
                }
            }
            SaveJson(Path.Combine(StateDir, "pending-alerts.json"), list);
        }

        private static void WriteCliResult(string text)
        {
            try
            {
                File.WriteAllText(Path.Combine(StateDir, "last-cli.txt"), text + "\r\n", new UTF8Encoding(false));
            }
            catch { }
            try
            {
                using (Stream stdout = Console.OpenStandardOutput())
                {
                    if (stdout != null && stdout != Stream.Null)
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(text + Environment.NewLine);
                        stdout.Write(bytes, 0, bytes.Length);
                        stdout.Flush();
                    }
                }
            }
            catch { }
        }

        private static int PrintStatus()
        {
            string stPath = Path.Combine(StateDir, "status.json");
            if (File.Exists(stPath))
            {
                WriteCliResult(File.ReadAllText(stPath, Encoding.UTF8));
            }
            else
            {
                WriteCliResult("尚无采样快照，请运行 pcmon now 触发首次采集。");
            }
            return 0;
        }

        internal static void OpenDashboard()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "http://127.0.0.1:" + ReadActivePort() + "/",
                    UseShellExecute = true
                });
            }
            catch
            {
                string html = Path.Combine(RootDir, "dashboard.html");
                if (File.Exists(html))
                    Process.Start(new ProcessStartInfo { FileName = html, UseShellExecute = true });
            }
        }

        private static double GetUserIdleMinutes()
        {
            Native.LASTINPUTINFO lii = new Native.LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
            if (!Native.GetLastInputInfo(ref lii)) return 0;
            uint nowTick = (uint)(Native.GetTickCount64() & 0xFFFFFFFFUL);
            uint diffMs = unchecked(nowTick - lii.dwTime);
            return Math.Round(diffMs / 60000.0, 2);
        }

        private static int RunHiddenProcess(string fileName, string arguments, int timeoutMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                if (!p.WaitForExit(timeoutMs)) return -1;
                return p.ExitCode;
            }
        }

        private static bool IsInList(string name, List<string> list)
        {
            if (string.IsNullOrEmpty(name) || list == null) return false;
            foreach (string item in list)
            {
                if (string.Equals(name, item, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static long ToUnixSeconds(DateTime utc)
        {
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private static string ComputeSha256(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static string XmlEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");
        }

        private static string SanitizeJsToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return "proc";
            return s.Replace("\\", "").Replace("\"", "").Replace("|", "").Replace(":", "");
        }

        private static string SafeSingleLine(string s, int maxLen)
        {
            string clean = Regex.Replace(s ?? "", @"\s+", " ").Trim();
            return clean.Length <= maxLen ? clean : clean.Substring(0, maxLen) + "...";
        }

        private static T LoadJsonOrDefault<T>(string path, T fallback)
        {
            if (!File.Exists(path)) return fallback;
            try
            {
                return Json.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch
            {
                return fallback;
            }
        }

        private static void SaveJson(string path, object obj)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Json.Serialize(obj), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        private static void LogError(string where, Exception ex)
        {
            try
            {
                string line = string.Format("[{0}] {1}: {2}\r\n", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), where, ex.Message);
                File.AppendAllText(Path.Combine(StateDir, "error.log"), line, Encoding.UTF8);
            }
            catch { }
        }
    }
}
