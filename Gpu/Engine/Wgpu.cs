// Copyright (c) Ice Tea Group LLC.

#pragma warning disable SA1300 // The names of the C API
#pragma warning disable SA1201 // Types, then functions, as in the header

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Gpu;

/// <summary>The part of the C API of wgpu-native v29.0.1.1 (webgpu.h, wgpu.h) that the compute passes use.</summary>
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
	public const ulong CopySrc = 4;
	public const ulong CopyDst = 8;
	public const ulong Uniform = 0x40;
	public const ulong Storage = 0x80;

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

	// WGPUInstanceExtras: what follows the flags keeps its default, zero.
	[StructLayout(LayoutKind.Sequential)]
	public struct InstanceExtras
	{
		public nint Next;
		public int SType;
		public ulong Backends;
		public ulong Flags;
		public fixed ulong Rest[32];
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

	[DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
	public static extern uint wgpuGetVersion();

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
	public static extern void wgpuDeviceDestroy(nint device);
}
