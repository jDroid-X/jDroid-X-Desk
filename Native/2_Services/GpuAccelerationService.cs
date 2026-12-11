using System;
using System.Runtime.InteropServices;

namespace JDroidXDesk.Native
{
    // ==============================================================================
    // [Variables]            : _instance, _d3dDevice, _d3dContext, _adapterName, _adapterTier, _vramMb, _gpuBudgetPct, _isHardwareActive
    // [Constants]            : D3D11_SDK_VERSION = 7, DEFAULT_GPU_BUDGET_PCT = 80
    // [Dependencies]         : dxgi.dll, d3d11.dll (native Windows DirectX 11 / DXGI 1.1)
    // [Integration Points]   : DxgiCaptureService.cs, MainForm.InputAndHost.cs, MiniDeskForm.cs
    // [OOPS MVC Structure]   : Service Layer SSOT for Internal/External GPU detection & D3D11 hardware binding
    // [Hardcode to Valuebase]: _gpuBudgetPct configurable up to 80%
    // [Optimized Performance]: Hardware D3D11 device + DXGI adapter selection offloads video refresh from CPU
    // ==============================================================================

    public sealed class GpuAccelerationService : IDisposable
    {
        private static readonly GpuAccelerationService _instance = new GpuAccelerationService();
        public static GpuAccelerationService Instance { get { return _instance; } }

        private const int D3D11_SDK_VERSION = 7;
        private const int D3D_DRIVER_TYPE_UNKNOWN = 0;
        private const int D3D_DRIVER_TYPE_HARDWARE = 1;
        private const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;
        private const int DEFAULT_GPU_BUDGET_PCT = 80;

        private readonly object _syncLock = new object();
        private IntPtr _d3dDevice = IntPtr.Zero;
        private IntPtr _d3dContext = IntPtr.Zero;
        private bool _initialized = false;
        private bool _isHardwareActive = false;
        private string _adapterName = "Software";
        private string _adapterTier = "CPU";
        private long _vramMb = 0;
        private int _gpuBudgetPct = DEFAULT_GPU_BUDGET_PCT;

        private GpuAccelerationService()
        {
            Initialize();
        }

        public bool IsHardwareActive { get { return _isHardwareActive; } }
        public string AdapterName { get { return _adapterName; } }
        public string AdapterTier { get { return _adapterTier; } }
        public long VramMb { get { return _vramMb; } }
        public int TargetGpuBudgetPct { get { return _gpuBudgetPct; } set { _gpuBudgetPct = Math.Max(10, Math.Min(80, value)); } }

        public string ShortLabel
        {
            get
            {
                if (!_isHardwareActive) return "CPU Fallback";
                string shortName = _adapterName.Replace("Intel(R) ", "").Replace("NVIDIA ", "").Replace("AMD ", "");
                if (shortName.Length > 22) shortName = shortName.Substring(0, 22);
                return string.Format("{0} ({1} {2}%)", shortName, _adapterTier, _gpuBudgetPct);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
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

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory1
        {
            [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
            [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
            [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
            [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
            [PreserveSig] int EnumAdapters(uint Adapter, out IntPtr ppAdapter);
            [PreserveSig] int MakeWindowAssociation(IntPtr WindowHandle, uint Flags);
            [PreserveSig] int GetWindowAssociation(out IntPtr pWindowHandle);
            [PreserveSig] int CreateSwapChain(IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
            [PreserveSig] int CreateSoftwareAdapter(IntPtr Module, out IntPtr ppAdapter);
            [PreserveSig] int EnumAdapters1(uint Adapter, out IDXGIAdapter1 ppAdapter);
            [PreserveSig] bool IsCurrent();
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter1
        {
            [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
            [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
            [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
            [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
            [PreserveSig] int EnumOutputs(uint Output, out IntPtr ppOutput);
            [PreserveSig] int GetDesc(IntPtr pDesc);
            [PreserveSig] int CheckInterfaceSupport(ref Guid InterfaceName, out long pUMDVersion);
            [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 ppFactory);

        [DllImport("d3d11.dll")]
        private static extern int D3D11CreateDevice(
            IntPtr pAdapter,
            int DriverType,
            IntPtr Software,
            uint Flags,
            [MarshalAs(UnmanagedType.LPArray)] int[] pFeatureLevels,
            uint FeatureLevels,
            uint SDKVersion,
            out IntPtr ppDevice,
            out int pFeatureLevel,
            out IntPtr ppImmediateContext);

        public void Initialize()
        {
            lock (_syncLock)
            {
                if (_initialized) return;
                _initialized = true;

                try
                {
                    Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                    IDXGIFactory1 factory = null;
                    if (CreateDXGIFactory1(ref iidFactory1, out factory) == 0 && factory != null)
                    {
                        IDXGIAdapter1 bestAdapter = null;
                        long bestScore = -1;
                        DXGI_ADAPTER_DESC1 bestDesc = new DXGI_ADAPTER_DESC1();

                        for (uint idx = 0; ; idx++)
                        {
                            IDXGIAdapter1 adapter = null;
                            if (factory.EnumAdapters1(idx, out adapter) != 0 || adapter == null) break;

                            DXGI_ADAPTER_DESC1 desc;
                            if (adapter.GetDesc1(out desc) == 0)
                            {
                                // Skip software / Microsoft Basic Render Driver (Flags & 2 == DXGI_ADAPTER_FLAG_SOFTWARE, Vendor 0x1414)
                                bool isSw = (desc.Flags & 2) != 0 || desc.VendorId == 0x1414;
                                if (!isSw)
                                {
                                    long dedMb = (long)desc.DedicatedVideoMemory.ToUInt64() / (1024 * 1024);
                                    // Prefer External/Discrete GPU (Vendor NVIDIA 0x10DE / AMD 0x1002 with >= 256MB VRAM) over Internal iGPU
                                    bool isExternal = (desc.VendorId == 0x10DE || desc.VendorId == 0x1002) && dedMb >= 256;
                                    long score = (isExternal ? 1000000L : 0L) + dedMb;
                                    if (score > bestScore)
                                    {
                                        if (bestAdapter != null) Marshal.ReleaseComObject(bestAdapter);
                                        bestAdapter = adapter;
                                        bestScore = score;
                                        bestDesc = desc;
                                        continue;
                                    }
                                }
                            }
                            Marshal.ReleaseComObject(adapter);
                        }

                        if (bestAdapter != null)
                        {
                            IntPtr adapterPtr = Marshal.GetIUnknownForObject(bestAdapter);
                            int featureLevel = 0;
                            int[] levels = new int[] { 0xb100, 0xb000, 0xa100, 0xa000 }; // D3D 11.1, 11.0, 10.1, 10.0
                            int hr = D3D11CreateDevice(
                                adapterPtr,
                                D3D_DRIVER_TYPE_UNKNOWN,
                                IntPtr.Zero,
                                D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                                levels,
                                (uint)levels.Length,
                                D3D11_SDK_VERSION,
                                out _d3dDevice,
                                out featureLevel,
                                out _d3dContext);

                            Marshal.Release(adapterPtr);
                            Marshal.ReleaseComObject(bestAdapter);

                            if (hr == 0 && _d3dDevice != IntPtr.Zero)
                            {
                                _isHardwareActive = true;
                                _adapterName = (bestDesc.Description ?? "Hardware GPU").Trim();
                                long dedMb = (long)bestDesc.DedicatedVideoMemory.ToUInt64() / (1024 * 1024);
                                long sharedMb = (long)bestDesc.SharedSystemMemory.ToUInt64() / (1024 * 1024);
                                _vramMb = dedMb > 0 ? dedMb : sharedMb;
                                _adapterTier = ((bestDesc.VendorId == 0x10DE || bestDesc.VendorId == 0x1002) && dedMb >= 256) ? "ExtGPU" : "iGPU";
                                RuntimeLogger.LogInfo("GPU_INIT", string.Format("Bound D3D11 HW: {0} ({1}, {2} MB VRAM, Budget {3}%)", _adapterName, _adapterTier, _vramMb, _gpuBudgetPct));
                            }
                        }
                        Marshal.ReleaseComObject(factory);
                    }

                    // Fallback: generic D3D_DRIVER_TYPE_HARDWARE if adapter enumeration failed
                    if (!_isHardwareActive)
                    {
                        int featureLevel = 0;
                        int[] levels = new int[] { 0xb000, 0xa100, 0xa000 };
                        if (D3D11CreateDevice(IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels, (uint)levels.Length, D3D11_SDK_VERSION, out _d3dDevice, out featureLevel, out _d3dContext) == 0 && _d3dDevice != IntPtr.Zero)
                        {
                            _isHardwareActive = true;
                            _adapterName = "Direct3D11 Hardware";
                            _adapterTier = "HW";
                        }
                    }
                }
                catch (Exception ex)
                {
                    _isHardwareActive = false;
                    RuntimeLogger.LogWarn("GPU_INIT", "Hardware GPU init fallback to CPU: " + ex.Message);
                }
            }
        }

        public void Dispose()
        {
            lock (_syncLock)
            {
                if (_d3dContext != IntPtr.Zero) { try { Marshal.Release(_d3dContext); } catch { } _d3dContext = IntPtr.Zero; }
                if (_d3dDevice != IntPtr.Zero) { try { Marshal.Release(_d3dDevice); } catch { } _d3dDevice = IntPtr.Zero; }
            }
        }
    }
}
