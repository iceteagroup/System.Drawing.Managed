// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Provides a callback method for the <see cref="EnumerateMetafile(Metafile, PointF, EnumerateMetafileProc)"/> method.
	/// </summary>
	/// <param name="recordType">Member of the <see cref="EmfPlusRecordType"/> enumeration that specifies the type of metafile record.</param>
	/// <param name="flags">Set of flags that specify attributes of the record (0 for WMF and EMF records).</param>
	/// <param name="dataSize">Number of bytes in the record data.</param>
	/// <param name="data">Pointer to a buffer that contains the record data, or <see cref="IntPtr.Zero"/> when there is no data. It is valid only during the callback.</param>
	/// <param name="callbackData">Not used.</param>
	/// <returns>Return <see langword="true"/> if you want to continue enumerating records; otherwise, <see langword="false"/>: the enumeration then ends with an
	/// <see cref="System.Runtime.InteropServices.ExternalException"/> ("Function was ended."), as with GDI+.</returns>
	public delegate bool EnumerateMetafileProc(EmfPlusRecordType recordType, int flags, int dataSize, IntPtr data, PlayRecordCallback? callbackData);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoint, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoint, callback, callbackData, null);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, PointF destPoint, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, (PointF)destPoint, new RectangleF(0, 0, metafile.Width, metafile.Height), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoint, srcRect, srcUnit, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoint, srcRect, srcUnit, callback, callbackData, null);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="unit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, PointF destPoint, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, (PointF)destPoint, ConvertSrcToPixelRect(srcRect, unit, metafile), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoint, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoint, callback, callbackData, null);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, Point destPoint, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, (PointF)destPoint, new RectangleF(0, 0, metafile.Width, metafile.Height), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoint, srcRect, srcUnit, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoint, srcRect, srcUnit, callback, callbackData, null);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display at a specified point.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoint">Structure that specifies the location of the upper-left corner of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="unit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, Point destPoint, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, (PointF)destPoint, ConvertSrcToPixelRect(srcRect, unit, metafile), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destRect, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destRect, callback, callbackData, null);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, RectangleF destRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destRect, new RectangleF(0, 0, metafile.Width, metafile.Height), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destRect, srcRect, srcUnit, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destRect, srcRect, srcUnit, callback, callbackData, null);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="unit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, RectangleF destRect, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destRect, ConvertSrcToPixelRect(srcRect, unit, metafile), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destRect, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destRect, callback, callbackData, null);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, Rectangle destRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destRect, new RectangleF(0, 0, metafile.Width, metafile.Height), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destRect, srcRect, srcUnit, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destRect, srcRect, srcUnit, callback, callbackData, null);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified rectangle.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destRect">Structure that specifies the location and size of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="unit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, Rectangle destRect, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destRect, ConvertSrcToPixelRect(srcRect, unit, metafile), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoints, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoints, callback, callbackData, null);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destPoints, new RectangleF(0, 0, metafile.Width, metafile.Height), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, callbackData, null);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="unit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, PointF[] destPoints, RectangleF srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destPoints, ConvertSrcToPixelRect(srcRect, unit, metafile), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoints, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoints, callback, callbackData, null);

	/// <summary>
	/// Sends the records of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, Point[] destPoints, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destPoints, new RectangleF(0, 0, metafile.Width, metafile.Height), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback)
		=> this.EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, IntPtr.Zero);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, EnumerateMetafileProc callback, IntPtr callbackData)
		=> this.EnumerateMetafile(metafile, destPoints, srcRect, srcUnit, callback, callbackData, null);

	/// <summary>
	/// Sends the records in a selected rectangle of the specified <see cref="Metafile"/>, one at a time, to a callback method for display in a specified parallelogram.
	/// </summary>
	/// <param name="metafile"><see cref="Metafile"/> to enumerate.</param>
	/// <param name="destPoints">Array of three structures that define a parallelogram that determines the size and location of the drawn metafile.</param>
	/// <param name="srcRect">Structure that specifies the portion of the metafile, relative to its upper-left corner, to draw.</param>
	/// <param name="unit">Member of the <see cref="GraphicsUnit"/> enumeration that specifies the unit of measure used to determine the portion of the metafile that the rectangle specified by the <paramref name="srcRect"/> parameter contains.</param>
	/// <param name="callback"><see cref="EnumerateMetafileProc"/> delegate that specifies the method to which the metafile records are sent.</param>
	/// <param name="callbackData">Internal pointer that is required, but ignored. You can pass <see cref="IntPtr.Zero"/> for this parameter.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes"/> that specifies image attribute information for the drawn image.</param>
	public void EnumerateMetafile(Metafile metafile, Point[] destPoints, Rectangle srcRect, GraphicsUnit unit, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		this.EnumerateMetafileCore(metafile, destPoints, ConvertSrcToPixelRect(srcRect, unit, metafile), callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Enumerates the records of a metafile drawn into a parallelogram: the destination of the source rectangle at
	/// the size of the source rectangle at the resolution of this <see cref="Graphics"/>, like
	/// <see cref="DrawImage(Image, float, float, RectangleF, GraphicsUnit)"/>.
	/// </summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="destPoint">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="callbackData">The callback data.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	private void EnumerateMetafileCore(Metafile metafile, PointF destPoint, RectangleF srcRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		SizeF size = this.GetNaturalSize(metafile, srcRect.Width, srcRect.Height);
		this.EnumerateMetafileCore(metafile, new RectangleF(destPoint.X, destPoint.Y, size.Width, size.Height), srcRect, callback, callbackData, imageAttr);
	}

	/// <summary>Enumerates the records of a metafile drawn into a rectangle.</summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="destRect">The destination rectangle in world coordinates.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="callbackData">The callback data.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	private void EnumerateMetafileCore(Metafile metafile, RectangleF destRect, RectangleF srcRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
		=> this.EnumerateMetafileCore(
			metafile,
			destRect.Location,
			new PointF(destRect.Right, destRect.Top),
			new PointF(destRect.Left, destRect.Bottom),
			srcRect,
			callback,
			callbackData,
			imageAttr);

	/// <summary>Enumerates the records of a metafile drawn into a parallelogram.</summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="callbackData">The callback data.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	private void EnumerateMetafileCore(Metafile metafile, Point[] destPoints, RectangleF srcRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(destPoints);
		this.EnumerateMetafileCore(metafile, Array.ConvertAll(destPoints, p => (PointF)p), srcRect, callback, callbackData, imageAttr);
	}

	/// <summary>Enumerates the records of a metafile drawn into a parallelogram.</summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="callbackData">The callback data.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	private void EnumerateMetafileCore(Metafile metafile, PointF[] destPoints, RectangleF srcRect, EnumerateMetafileProc callback, IntPtr callbackData, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(destPoints);
		if (destPoints.Length != 3)
		{
			throw new ArgumentException("Invalid number of points. Must be 3 or 4.", nameof(destPoints));
		}

		this.EnumerateMetafileCore(metafile, destPoints[0], destPoints[1], destPoints[2], srcRect, callback, callbackData, imageAttr);
	}

	/// <summary>
	/// Enumerates the records of a metafile whose <paramref name="srcRect"/> portion is drawn into the parallelogram
	/// defined by three points in world coordinates, as <see cref="DrawImage(Image, PointF[], RectangleF, GraphicsUnit, ImageAttributes?)"/>
	/// draws it: the records the callback plays with <see cref="Metafile.PlayRecord"/> are drawn where DrawImage draws
	/// them, under the clip and the world transformation. With image attributes the records are played into a raster
	/// of the size of the metafile in pixels, which is drawn with the attributes when the enumeration ends (as
	/// DrawImage draws a metafile with image attributes).
	/// </summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="callbackData">
	/// The callback data: <see cref="IntPtr.Zero"/>, or a function pointer passed to the callback as a
	/// <see cref="PlayRecordCallback"/>.
	/// </param>
	/// <param name="imageAttr">The optional image attributes.</param>
	private void EnumerateMetafileCore(
		Metafile metafile,
		PointF upperLeft,
		PointF upperRight,
		PointF lowerLeft,
		RectangleF srcRect,
		EnumerateMetafileProc callback,
		IntPtr callbackData,
		ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(metafile);
		Arguments.ThrowIfNull(callback);
		this.ThrowIfDisposed();

		// GDI+ parity: unverified. GDI+ documents callbackData as not used; System.Drawing.Common passes a non-zero
		// pointer on to the callback as a PlayRecordCallback.
		PlayRecordCallback? playRecordCallback = callbackData == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<PlayRecordCallback>(callbackData);
		RectangleF frame = new(0, 0, metafile.Width, metafile.Height);
		if (imageAttr is not null)
		{
			this.EnumerateMetafileWithAttributes(metafile, upperLeft, upperRight, lowerLeft, srcRect, callback, playRecordCallback, imageAttr);
			return;
		}

		Matrix3x2 sourceToDevice = default;
		bool drawable = srcRect.Width != 0 && srcRect.Height != 0
			&& this.TryGetSourceToDevice(upperLeft, upperRight, lowerLeft, srcRect, out sourceToDevice, out _);
		GraphicsState state = this.Save();
		bool completed;
		try
		{
			if (drawable)
			{
				this.SetMetafileTarget(sourceToDevice, srcRect);
			}

			using MetafileEnumeration enumeration = MetafileEnumeration.Begin(metafile, drawable ? this : null, frame);
			completed = EnumerateRecords(enumeration, callback, playRecordCallback);
		}
		finally
		{
			this.Restore(state);
		}

		ThrowIfAborted(completed);
	}

	/// <summary>
	/// Reports an enumeration that the callback stopped: GDI+ ends it with the Aborted status, which
	/// System.Drawing.Common throws as an <see cref="ExternalException"/> ("Function was ended."). The records played
	/// before stay drawn and the state of the <see cref="Graphics"/> is restored, so it remains usable.
	/// </summary>
	/// <param name="completed">Whether the enumeration reached the end of the metafile.</param>
	/// <exception cref="ExternalException"><paramref name="completed"/> is <see langword="false"/>.</exception>
	private static void ThrowIfAborted(bool completed)
	{
		if (!completed)
		{
			throw new ExternalException("Function was ended.");
		}
	}

	/// <summary>
	/// Enumerates the records of a metafile drawn with image attributes: the records the callback plays are drawn
	/// into a transparent raster of the size of the metafile in pixels, then the raster is drawn with the attributes.
	/// </summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="playRecordCallback">The callback data passed to the callback.</param>
	/// <param name="imageAttr">The image attributes.</param>
	private void EnumerateMetafileWithAttributes(
		Metafile metafile,
		PointF upperLeft,
		PointF upperRight,
		PointF lowerLeft,
		RectangleF srcRect,
		EnumerateMetafileProc callback,
		PlayRecordCallback? playRecordCallback,
		ImageAttributes imageAttr)
	{
		int width = metafile.Width, height = metafile.Height;
		if (width <= 0 || height <= 0 || (long)width * height > Metafile.MaxRasterPixels)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter);
		}

		PixelBuffer raster = new(width, height, PixelLayout.Format32bppArgb);
		try
		{
			// A wrapper over the raster: it is not disposed (the raster is released below) and its finalizer is
			// suppressed.
			Bitmap target = new(raster);
			GC.SuppressFinalize(target);
			bool completed;
			using (Graphics graphics = FromImage(target))
			{
				using MetafileEnumeration enumeration = MetafileEnumeration.Begin(metafile, graphics, new RectangleF(0, 0, width, height));
				completed = EnumerateRecords(enumeration, callback, playRecordCallback);
			}

			// The records played before the callback stopped the enumeration are drawn, then the abort is reported.
			this.DrawImageCore(target, upperLeft, upperRight, lowerLeft, srcRect, imageAttr);
			ThrowIfAborted(completed);
		}
		finally
		{
			raster.Release();
		}
	}

	/// <summary>
	/// Reports the records of an enumeration to the callback, each in a pinned buffer that holds a copy of the record
	/// data (so the callback cannot change the metafile) and is valid during the callback only.
	/// </summary>
	/// <param name="enumeration">The enumeration.</param>
	/// <param name="callback">The callback.</param>
	/// <param name="playRecordCallback">The callback data passed to the callback.</param>
	/// <returns><see langword="false"/> when the callback stopped the enumeration before its end.</returns>
	private static unsafe bool EnumerateRecords(MetafileEnumeration enumeration, EnumerateMetafileProc callback, PlayRecordCallback? playRecordCallback)
	{
		MetafileRecordCursor cursor = enumeration.CreateCursor();
		byte[] data = enumeration.Data;
		byte[]? buffer = null;
		int used = 0;
		try
		{
			while (cursor.MoveNext(out MetafileRecordInfo record))
			{
				// The cursor keeps every record within the metafile; AsSpan checks it again.
				ReadOnlySpan<byte> recordData = data.AsSpan(record.Offset, record.Length);
				bool more;
				if (recordData.IsEmpty)
				{
					more = callback((EmfPlusRecordType)record.Type, record.Flags, 0, IntPtr.Zero, playRecordCallback);
				}
				else
				{
					if (buffer is null || buffer.Length < recordData.Length)
					{
						if (buffer is not null)
						{
							Array.Clear(buffer, 0, used);
							LargeArrayPool<byte>.Return(buffer);
							buffer = null;
						}

						used = 0;
						buffer = LargeArrayPool<byte>.Rent(recordData.Length);
					}

					recordData.CopyTo(buffer);
					used = Math.Max(used, recordData.Length);
					fixed (byte* pointer = buffer)
					{
						more = callback((EmfPlusRecordType)record.Type, record.Flags, recordData.Length, (IntPtr)pointer, playRecordCallback);
					}
				}

				if (!more)
				{
					return false;
				}
			}

			return true;
		}
		finally
		{
			if (buffer is not null)
			{
				Array.Clear(buffer, 0, used);
				LargeArrayPool<byte>.Return(buffer);
			}
		}
	}
}
