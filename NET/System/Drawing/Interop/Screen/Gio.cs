// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// The GLib, GObject and GIO (GDBus) functions of the Wayland screen capture, loaded at run time from
/// libglib-2.0.so.0, libgobject-2.0.so.0 and libgio-2.0.so.0 (present on every Linux and FreeBSD desktop).
/// </summary>
/// <remarks>
/// Only functions with fixed arguments are used: GVariant values are built from their text form
/// (<c>g_variant_parse</c>) instead of the variadic <c>g_variant_new</c>.
/// </remarks>
internal sealed unsafe class Gio
{
	/// <summary>GDBusConnectionFlags: AUTHENTICATION_CLIENT | MESSAGE_BUS_CONNECTION.</summary>
	internal const int BusClientFlags = 1 | 8;

	/// <summary>GBusType: SESSION.</summary>
	internal const int SessionBus = 2;

	private static readonly Lazy<Gio?> Instance = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

	private Gio(IntPtr glib, IntPtr gobject, IntPtr gio)
	{
		this.Free = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(glib, "g_free");
		this.ErrorFree = (delegate* unmanaged[Cdecl]<GError*, void>)NativeLibrary.GetExport(glib, "g_error_free");
		this.MainContextNew = (delegate* unmanaged[Cdecl]<IntPtr>)NativeLibrary.GetExport(glib, "g_main_context_new");
		this.MainContextUnref = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(glib, "g_main_context_unref");
		this.MainContextPushThreadDefault = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(glib, "g_main_context_push_thread_default");
		this.MainContextPopThreadDefault = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(glib, "g_main_context_pop_thread_default");
		this.MainContextIteration = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)NativeLibrary.GetExport(glib, "g_main_context_iteration");
		this.VariantTypeNew = (delegate* unmanaged[Cdecl]<byte*, IntPtr>)NativeLibrary.GetExport(glib, "g_variant_type_new");
		this.VariantTypeFree = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(glib, "g_variant_type_free");
		this.VariantParse = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte**, GError**, IntPtr>)NativeLibrary.GetExport(glib, "g_variant_parse");
		this.VariantUnref = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(glib, "g_variant_unref");
		this.VariantGetChildValue = (delegate* unmanaged[Cdecl]<IntPtr, nuint, IntPtr>)NativeLibrary.GetExport(glib, "g_variant_get_child_value");
		this.VariantGetString = (delegate* unmanaged[Cdecl]<IntPtr, nuint*, byte*>)NativeLibrary.GetExport(glib, "g_variant_get_string");
		this.VariantGetUInt32 = (delegate* unmanaged[Cdecl]<IntPtr, uint>)NativeLibrary.GetExport(glib, "g_variant_get_uint32");
		this.VariantLookupValue = (delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr, IntPtr>)NativeLibrary.GetExport(glib, "g_variant_lookup_value");
		this.ObjectUnref = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(gobject, "g_object_unref");
		this.AddressGetForBusSync = (delegate* unmanaged[Cdecl]<int, IntPtr, GError**, IntPtr>)NativeLibrary.GetExport(gio, "g_dbus_address_get_for_bus_sync");
		this.ConnectionNewForAddressSync = (delegate* unmanaged[Cdecl]<byte*, int, IntPtr, IntPtr, GError**, IntPtr>)NativeLibrary.GetExport(gio, "g_dbus_connection_new_for_address_sync");
		this.ConnectionCloseSync = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, GError**, int>)NativeLibrary.GetExport(gio, "g_dbus_connection_close_sync");
		this.ConnectionGetUniqueName = (delegate* unmanaged[Cdecl]<IntPtr, byte*>)NativeLibrary.GetExport(gio, "g_dbus_connection_get_unique_name");
		this.ConnectionCallSync = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, byte*, IntPtr, IntPtr, int, int, IntPtr, GError**, IntPtr>)NativeLibrary.GetExport(gio, "g_dbus_connection_call_sync");
		this.ConnectionSignalSubscribe = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, byte*, byte*, int, IntPtr, IntPtr, IntPtr, uint>)NativeLibrary.GetExport(gio, "g_dbus_connection_signal_subscribe");
		this.ConnectionSignalUnsubscribe = (delegate* unmanaged[Cdecl]<IntPtr, uint, void>)NativeLibrary.GetExport(gio, "g_dbus_connection_signal_unsubscribe");
	}

	/// <summary>Gets the functions, or null when the libraries are not installed.</summary>
	public static Gio? Library => Instance.Value;

	public delegate* unmanaged[Cdecl]<IntPtr, void> Free { get; }

	public delegate* unmanaged[Cdecl]<GError*, void> ErrorFree { get; }

	public delegate* unmanaged[Cdecl]<IntPtr> MainContextNew { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, void> MainContextUnref { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, void> MainContextPushThreadDefault { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, void> MainContextPopThreadDefault { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, int, int> MainContextIteration { get; }

	public delegate* unmanaged[Cdecl]<byte*, IntPtr> VariantTypeNew { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, void> VariantTypeFree { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte**, GError**, IntPtr> VariantParse { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, void> VariantUnref { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, nuint, IntPtr> VariantGetChildValue { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, nuint*, byte*> VariantGetString { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, uint> VariantGetUInt32 { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr, IntPtr> VariantLookupValue { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, void> ObjectUnref { get; }

	public delegate* unmanaged[Cdecl]<int, IntPtr, GError**, IntPtr> AddressGetForBusSync { get; }

	public delegate* unmanaged[Cdecl]<byte*, int, IntPtr, IntPtr, GError**, IntPtr> ConnectionNewForAddressSync { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, GError**, int> ConnectionCloseSync { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, byte*> ConnectionGetUniqueName { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, byte*, IntPtr, IntPtr, int, int, IntPtr, GError**, IntPtr> ConnectionCallSync { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, byte*, byte*, int, IntPtr, IntPtr, IntPtr, uint> ConnectionSignalSubscribe { get; }

	public delegate* unmanaged[Cdecl]<IntPtr, uint, void> ConnectionSignalUnsubscribe { get; }

	/// <summary>Returns a NUL-terminated UTF-8 copy of a string, for the <c>gchar*</c> arguments.</summary>
	/// <param name="text">The string.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

	/// <summary>Reads a <c>gchar*</c>.</summary>
	/// <param name="text">The NUL-terminated UTF-8 text, or null.</param>
	/// <returns>The string, or null.</returns>
	public static string? String(byte* text) => text is null ? null : Marshal.PtrToStringUTF8((IntPtr)text);

	/// <summary>Returns the message of a <c>GError</c> and frees it; null when there is none.</summary>
	/// <param name="error">The error.</param>
	/// <returns>The message.</returns>
	public string? TakeError(GError* error)
	{
		if (error is null)
		{
			return null;
		}

		string message = String(error->Message) ?? $"error {error->Code}";
		this.ErrorFree(error);
		return message;
	}

	/// <summary>Parses a GVariant from its text form, with an optional type.</summary>
	/// <param name="type">The type string (<c>"(sa{sv})"</c>), or null to infer it.</param>
	/// <param name="text">The text.</param>
	/// <returns>The value (a non-floating reference), or zero.</returns>
	public IntPtr Parse(string? type, string text)
	{
		IntPtr variantType = IntPtr.Zero;
		if (type is not null)
		{
			fixed (byte* t = Utf8(type))
			{
				variantType = this.VariantTypeNew(t);
			}
		}

		try
		{
			GError* error = null;
			fixed (byte* p = Utf8(text))
			{
				IntPtr value = this.VariantParse(variantType, p, null, null, &error);
				string? message = this.TakeError(error);
				return message is null ? value : throw new FormatException(message);
			}
		}
		finally
		{
			if (variantType != IntPtr.Zero)
			{
				this.VariantTypeFree(variantType);
			}
		}
	}

	/// <summary>Quotes a string for the GVariant text format.</summary>
	/// <param name="text">The string.</param>
	/// <returns>The quoted string.</returns>
	public static string Quote(string text) => "'" + text.Replace("\\", "\\\\").Replace("'", "\\'") + "'";

	private static Gio? Load()
	{
		if (!TryLoad(out IntPtr glib, "libglib-2.0.so.0", "libglib-2.0.so")
			|| !TryLoad(out IntPtr gobject, "libgobject-2.0.so.0", "libgobject-2.0.so")
			|| !TryLoad(out IntPtr gio, "libgio-2.0.so.0", "libgio-2.0.so"))
		{
			return null;
		}

		try
		{
			return new Gio(glib, gobject, gio);
		}
		catch (EntryPointNotFoundException)
		{
			return null;
		}
	}

	private static bool TryLoad(out IntPtr handle, params string[] names)
	{
		foreach (string name in names)
		{
			if (NativeLibrary.TryLoad(name, out handle))
			{
				return true;
			}
		}

		handle = IntPtr.Zero;
		return false;
	}

	/// <summary>GLib's <c>GError</c>.</summary>
	[StructLayout(LayoutKind.Sequential)]
	internal struct GError
	{
		public uint Domain;
		public int Code;
		public byte* Message;
	}
}
