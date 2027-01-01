// Copyright (c) Ice Tea Group LLC.

#pragma warning disable SA1300 // The names of the C API
#pragma warning disable SA1201 // Types, then functions, as in the header

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Gpu;

/// <summary>The part of the C API of wgpu-native v29.0.1.1 (webgpu.h, wgpu.h) that the package uses.</summary>
internal static unsafe class Wgpu
{
	public const string Lib = "wgpu_native";

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void ObjectCallback(int status, nint handle, StringView message, nint user1, nint user2);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void ErrorCallback(nint device, int type, StringView message, nint user1, nint user2);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void MapCallback(int status, StringView message, nint user1, nint user2);

	// WGPUBufferUsage
	public const ulong MapRead = 1;
	public const ulong MapWrite = 2;
	public const ulong CopySrc = 4;
	public const ulong CopyDst = 8;
	public const ulong Uniform = 0x40;
	public const ulong Storage = 0x80;

	/// <summary>WGPUNativeFeature_MappablePrimaryBuffers: the passes read buffers that the processor writes.</summary>
	public const int MappableBuffers = 0x0003000E;

	// WGPUTextureUsage
	public const int SurfaceTimeout = 3;
	public const int SurfaceOccluded = 0x00030001;

	/// <summary>WGPUDx12SwapchainKind: over the window with DirectComposition, which honors alpha.</summary>
	public const int SwapchainFromVisual = 2;
	public const ulong TextureCopySrc = 1;
	public const ulong TextureCopyDst = 2;
	public const ulong TextureBinding = 4;
	public const ulong RenderAttachment = 0x10;

	// WGPUTextureFormat_BGRA8Unorm
	public const int Bgra8 = 0x1B;

	// WGPUTextureFormat_R8Unorm
	public const int R8 = 1;

	/// <summary>Four half floats per pixel.</summary>
	public const int Rgba16Float = 0x28;

	[StructLayout(LayoutKind.Sequential)]
	public struct StringView
	{
		public byte* Data;
		public nuint Length;

		public override readonly string ToString() => this.Data == null ? string.Empty : Encoding.UTF8.GetString(this.Data, this.TextLength);

		// A length of SIZE_MAX means a zero-terminated text.
		private readonly int TextLength
		{
			get
			{
				if (this.Length != unchecked((nuint)(-1)))
				{
					return (int)this.Length;
				}

				int n = 0;
				while (this.Data[n] != 0)
				{
					n++;
				}

				return n;
			}
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct InstanceDescriptor
	{
		public InstanceExtras* Next;
		public nuint RequiredFeatureCount;
		public nint RequiredFeatures;
		public nint RequiredLimits;
	}

	// WGPUInstanceExtras: what has no name here keeps its default, zero.
	[StructLayout(LayoutKind.Sequential)]
	public struct InstanceExtras
	{
		public nint Next;
		public int SType;
		public ulong Backends;
		public ulong Flags;
		public int Dx12Compiler;
		public int Gles3Minor;
		public int GlFence;
		public StringView DxcPath;
		public int DxcModel;
		public int Dx12Swapchain;
		public fixed ulong Rest[32];
	}

	/// <summary>
	/// WGPUSurfaceSourceMetalLayer (a layer), WGPUSurfaceSourceXlibWindow (a display and a window),
	/// WGPUSurfaceSourceWindowsHWND (a module and a window) and WGPUSurfaceSourceWaylandSurface (a display and a surface).
	/// </summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct SurfaceSource
	{
		public nint Next;
		public int SType;
		public nint First;
		public ulong Second;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct SurfaceDescriptor
	{
		public SurfaceSource* Next;
		public StringView Label;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct SurfaceCapabilities
	{
		public nint Next;
		public ulong Usages;
		public nuint FormatCount;
		public int* Formats;
		public nuint PresentModeCount;
		public int* PresentModes;
		public nuint AlphaModeCount;
		public int* AlphaModes;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct SurfaceConfiguration
	{
		public nint Next;
		public nint Device;
		public int Format;
		public ulong Usage;
		public uint Width;
		public uint Height;
		public nuint ViewFormatCount;
		public nint ViewFormats;
		public int AlphaMode;
		public int PresentMode;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct SurfaceTexture
	{
		public nint Next;
		public nint Texture;
		public int Status;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct CallbackInfo
	{
		public nint Next;
		public int Mode;
		public nint Callback;
		public nint User1;
		public nint User2;
	}

	/// <summary>WGPUUncapturedErrorCallbackInfo: a callback info without a mode.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct ErrorCallbackInfo
	{
		public nint Next;
		public nint Callback;
		public nint User1;
		public nint User2;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct AdapterOptions
	{
		public nint Next;
		public int FeatureLevel;
		public int PowerPreference;
		public uint ForceFallback;
		public int Backend;
		public nint Surface;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct AdapterInfo
	{
		public nint Next;
		public StringView Vendor;
		public StringView Architecture;
		public StringView Device;
		public StringView Description;
		public int Backend;
		public int Type;
		public uint VendorId;
		public uint DeviceId;
		public uint SubgroupMin;
		public uint SubgroupMax;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct Limits
	{
		public nint Next;
		public fixed uint A[14];
		public ulong MaxUniformBufferBindingSize;
		public ulong MaxStorageBufferBindingSize;
		public fixed uint B[3];
		public ulong MaxBufferSize;
		public fixed uint C[12];
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct DeviceDescriptor
	{
		public nint Next;
		public StringView Label;
		public nuint FeatureCount;
		public nint Features;
		public Limits* Limits;
		public nint QueueNext;
		public StringView QueueLabel;
		public CallbackInfo Lost;
		public ErrorCallbackInfo Error;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct BufferDescriptor
	{
		public nint Next;
		public StringView Label;
		public ulong Usage;
		public ulong Size;
		public uint Mapped;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct WgslSource
	{
		public nint Next;
		public int SType;
		public StringView Code;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct ModuleDescriptor
	{
		public WgslSource* Next;
		public StringView Label;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct PipelineDescriptor
	{
		public nint Next;
		public StringView Label;
		public nint Layout;
		public nint StageNext;
		public nint Module;
		public StringView EntryPoint;
		public nuint ConstantCount;
		public nint Constants;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct BindGroupEntry
	{
		public nint Next;
		public uint Binding;
		public nint Buffer;
		public ulong Offset;
		public ulong Size;
		public nint Sampler;
		public nint TextureView;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct BindGroupDescriptor
	{
		public nint Next;
		public StringView Label;
		public nint Layout;
		public nuint Count;
		public BindGroupEntry* Entries;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct VertexState
	{
		public nint Next;
		public nint Module;
		public StringView EntryPoint;
		public nuint ConstantCount;
		public nint Constants;
		public nuint BufferCount;
		public nint Buffers;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct PrimitiveState
	{
		public nint Next;
		public int Topology;
		public int StripIndexFormat;
		public int FrontFace;
		public int CullMode;
		public uint UnclippedDepth;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct MultisampleState
	{
		public nint Next;
		public uint Count;
		public uint Mask;
		public uint AlphaToCoverage;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct BlendState
	{
		public int ColorOperation;
		public int ColorSource;
		public int ColorDestination;
		public int AlphaOperation;
		public int AlphaSource;
		public int AlphaDestination;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct ColorTargetState
	{
		public nint Next;
		public int Format;
		public BlendState* Blend;
		public ulong WriteMask;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct FragmentState
	{
		public nint Next;
		public nint Module;
		public StringView EntryPoint;
		public nuint ConstantCount;
		public nint Constants;
		public nuint TargetCount;
		public ColorTargetState* Targets;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct RenderPipelineDescriptor
	{
		public nint Next;
		public StringView Label;
		public nint Layout;
		public VertexState Vertex;
		public PrimitiveState Primitive;
		public nint DepthStencil;
		public MultisampleState Multisample;
		public FragmentState* Fragment;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct ColorAttachment
	{
		public nint Next;
		public nint View;
		public uint DepthSlice;
		public nint ResolveTarget;
		public int LoadOperation;
		public int StoreOperation;
		public double ClearRed;
		public double ClearGreen;
		public double ClearBlue;
		public double ClearAlpha;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct RenderPassDescriptor
	{
		public nint Next;
		public StringView Label;
		public nuint ColorCount;
		public ColorAttachment* Colors;
		public nint DepthStencil;
		public nint OcclusionQueries;
		public nint Timestamps;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct Extent
	{
		public uint Width;
		public uint Height;
		public uint Depth;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct TextureDescriptor
	{
		public nint Next;
		public StringView Label;
		public ulong Usage;
		public int Dimension;
		public Extent Size;
		public int Format;
		public uint MipLevels;
		public uint Samples;
		public nuint ViewFormatCount;
		public nint ViewFormats;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct SamplerDescriptor
	{
		public nint Next;
		public StringView Label;
		public int AddressU;
		public int AddressV;
		public int AddressW;
		public int MagFilter;
		public int MinFilter;
		public int MipmapFilter;
		public float LodMin;
		public float LodMax;
		public int Compare;
		public ushort Anisotropy;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct TexturePlace
	{
		public nint Texture;
		public uint MipLevel;
		public uint X;
		public uint Y;
		public uint Z;
		public int Aspect;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct TextureRows
	{
		public ulong Offset;
		public uint BytesPerRow;
		public uint RowsPerImage;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct BufferPlace
	{
		public TextureRows Rows;
		public nint Buffer;
	}

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern uint wgpuGetVersion();

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateTexture(nint device, TextureDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateSampler(nint device, SamplerDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuSamplerRelease(nint sampler);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuTextureCreateView(nint texture, nint descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuTextureViewRelease(nint view);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuTextureRelease(nint texture);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateRenderPipeline(nint device, RenderPipelineDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuRenderPipelineGetBindGroupLayout(nint pipeline, uint group);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuRenderPipelineRelease(nint pipeline);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuCommandEncoderBeginRenderPass(nint encoder, RenderPassDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuRenderPassEncoderSetPipeline(nint pass, nint pipeline);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuRenderPassEncoderSetBindGroup(nint pass, uint index, nint group, nuint offsetCount, nint offsets);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuRenderPassEncoderDraw(nint pass, uint vertexCount, uint instanceCount, uint firstVertex, uint firstInstance);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuRenderPassEncoderEnd(nint pass);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuRenderPassEncoderRelease(nint pass);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuCommandEncoderCopyTextureToBuffer(nint encoder, TexturePlace* source, BufferPlace* target, Extent* size);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuCommandEncoderCopyTextureToTexture(nint encoder, TexturePlace* source, TexturePlace* target, Extent* size);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuQueueWriteTexture(nint queue, TexturePlace* target, void* data, nuint size, TextureRows* rows, Extent* extent);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuCreateInstance(InstanceDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern ulong wgpuInstanceRequestAdapter(nint instance, AdapterOptions* options, CallbackInfo callback);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuInstanceProcessEvents(nint instance);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern int wgpuAdapterGetInfo(nint adapter, AdapterInfo* info);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern int wgpuAdapterGetLimits(nint adapter, Limits* limits);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern ulong wgpuAdapterRequestDevice(nint adapter, DeviceDescriptor* descriptor, CallbackInfo callback);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceGetQueue(nint device);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateBuffer(nint device, BufferDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateShaderModule(nint device, ModuleDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateComputePipeline(nint device, PipelineDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuComputePipelineGetBindGroupLayout(nint pipeline, uint group);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateBindGroup(nint device, BindGroupDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuDeviceCreateCommandEncoder(nint device, nint descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuCommandEncoderBeginComputePass(nint encoder, nint descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuComputePassEncoderSetPipeline(nint pass, nint pipeline);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuComputePassEncoderSetBindGroup(nint pass, uint index, nint group, nuint offsetCount, nint offsets);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuComputePassEncoderDispatchWorkgroups(nint pass, uint x, uint y, uint z);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuComputePassEncoderEnd(nint pass);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuComputePassEncoderRelease(nint pass);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuCommandEncoderCopyBufferToBuffer(nint encoder, nint source, ulong sourceOffset, nint target, ulong targetOffset, ulong size);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuCommandEncoderFinish(nint encoder, nint descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuCommandEncoderRelease(nint encoder);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuCommandBufferRelease(nint commands);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuQueueWriteBuffer(nint queue, nint buffer, ulong offset, void* data, nuint size);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern ulong wgpuQueueSubmitForIndex(nint queue, nuint count, nint* commands);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern uint wgpuDevicePoll(nint device, uint wait, ulong* submission);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern ulong wgpuBufferMapAsync(nint buffer, ulong mode, nuint offset, nuint size, CallbackInfo callback);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void* wgpuBufferGetConstMappedRange(nint buffer, nuint offset, nuint size);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void* wgpuBufferGetMappedRange(nint buffer, nuint offset, nuint size);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern uint wgpuAdapterHasFeature(nint adapter, int feature);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuBufferUnmap(nint buffer);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuBufferRelease(nint buffer);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuBindGroupRelease(nint group);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuAdapterRelease(nint adapter);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuBindGroupLayoutRelease(nint layout);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuComputePipelineRelease(nint pipeline);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuShaderModuleRelease(nint module);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuQueueRelease(nint queue);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuDeviceRelease(nint device);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuDeviceAddRef(nint device);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuDeviceDestroy(nint device);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern nint wgpuInstanceCreateSurface(nint instance, SurfaceDescriptor* descriptor);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern int wgpuSurfaceGetCapabilities(nint surface, nint adapter, SurfaceCapabilities* capabilities);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuSurfaceCapabilitiesFreeMembers(SurfaceCapabilities capabilities);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuSurfaceConfigure(nint surface, SurfaceConfiguration* configuration);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuSurfaceGetCurrentTexture(nint surface, SurfaceTexture* texture);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern int wgpuSurfacePresent(nint surface);

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern void wgpuSurfaceRelease(nint surface);
}
