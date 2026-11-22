// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// The members WinForms uses beyond drawing: <see cref="Flush()"/>, <see cref="GetContextInfo(out PointF, out Region?)"/>,
/// <see cref="TransformElements"/> and <see cref="CopyFromScreen(Point, Point, Size, CopyPixelOperation)"/>.
/// </remarks>
public sealed partial class Graphics
{
	/// <summary>
	/// Gets or sets the elements of the world transformation of this <see cref="Graphics"/>, the same transformation
	/// as <see cref="Transform"/> without allocating a <see cref="Matrix"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned matrix is not invertible.</exception>
	public Matrix3x2 TransformElements
	{
		get
		{
			this.ThrowIfDisposed();
			return this.TransformElementsCore;
		}

		set
		{
			this.ThrowIfDisposed();
			if (!Matrix3x2.Invert(value, out _))
			{
				// GDI+ rejects a singular world transformation (as the Transform setter).
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.SettingRecorder?.SetWorldTransform(value);
			this.TransformElementsCore = value;
		}
	}

	/// <summary>
	/// Forces execution of all pending graphics operations and returns immediately without waiting for the operations
	/// to finish. This library draws synchronously, so there is nothing pending: the call only checks that the
	/// <see cref="Graphics"/> is not disposed.
	/// </summary>
	public void Flush() => this.Flush(FlushIntention.Flush);

	/// <summary>
	/// Forces execution of all pending graphics operations, waiting or not, as specified, to return before the
	/// operations finish. This library draws synchronously, so there is nothing pending: the call only checks that the
	/// <see cref="Graphics"/> is not disposed.
	/// </summary>
	/// <param name="intention">Whether the method returns immediately or waits for the operations to finish.</param>
	public void Flush(FlushIntention intention)
	{
		this.ThrowIfDisposed();

		// A graphics of a device context or a window (Windows) copies what was drawn to it.
		this.FlushDeviceContext();
	}

	/// <summary>
	/// Gets the cumulative graphics context: an array of two objects, the cumulative clip (<see cref="Region"/>, in the
	/// current world coordinates) and the cumulative transformation (<see cref="Matrix"/>).
	/// </summary>
	/// <returns>An <see cref="object"/> array with the <see cref="Region"/> and the <see cref="Matrix"/>.</returns>
	/// <remarks>The values follow the rules of <see cref="GetContextInfo(out PointF, out Region?)"/>.</remarks>
#if NET
	[Obsolete("Use the Graphics.GetContextInfo overloads that accept arguments for better performance and fewer allocations.", DiagnosticId = "SYSLIB0016", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
#else
	[Obsolete("Use the Graphics.GetContextInfo overloads that accept arguments for better performance and fewer allocations.")]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public object GetContextInfo()
	{
		this.ThrowIfDisposed();
		return new object[] { this.GetCumulativeClip(), new Matrix(this.GetCumulativeTransform()) };
	}

	/// <summary>
	/// Gets the cumulative offset: the translation of the world transformation and of the enclosing containers.
	/// </summary>
	/// <param name="offset">The cumulative offset.</param>
	/// <remarks>The rule is that of <see cref="GetContextInfo(out PointF, out Region?)"/>.</remarks>
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public void GetContextInfo(out PointF offset)
	{
		this.ThrowIfDisposed();
		Matrix3x2 transform = this.GetCumulativeTransform();
		offset = new PointF(transform.M31, transform.M32);
	}

	/// <summary>
	/// Gets the cumulative offset and clip region: the translation of the world transformation and of the enclosing
	/// containers, and the clip intersected with the clips of the enclosing containers.
	/// </summary>
	/// <param name="offset">The cumulative offset.</param>
	/// <param name="clip">The cumulative clip region, or <see langword="null"/> if it is infinite.</param>
	/// <remarks>
	/// <para>
	/// The rules, measured on GDI+ (System.Drawing.Common 9 on Windows, corpus case misc/get-context-info):
	/// </para>
	/// <list type="bullet">
	/// <item>The offset is the translation of the world transformation of the current level with the translation of
	/// each saved level prepended: each enclosing container and each <see cref="Save"/> state, with the translation
	/// of the world transformation when it was saved. Inside a container begun under a translation of (3, 4), a local
	/// transformation <c>Translate(10, 20); Scale(2, 2)</c> gives (16, 28), the translation (3, 4) scaled by the local
	/// transformation, not the device offset (13, 24). A Save does not reset the transformation, so its translation
	/// counts twice: <c>Translate(3, 4); Save(); Translate(10, 20); Scale(2, 2)</c> gives (13, 24) + 2 (3, 4) =
	/// (19, 32).</item>
	/// <item>The clip is the clip drawing uses (the containers' clips included) in the current world coordinates,
	/// through the real world to device transformation; an empty clip is an empty rectangle at the device origin
	/// (its bounds are the device origin in world coordinates).</item>
	/// </list>
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public void GetContextInfo(out PointF offset, out Region? clip)
	{
		this.GetContextInfo(out offset);
		Region cumulative = this.GetCumulativeClip();
		if (cumulative.IsInfinite())
		{
			cumulative.Dispose();
			clip = null;
		}
		else
		{
			clip = cumulative;
		}
	}

	/// <summary>
	/// Returns the transformation of <see cref="GetContextInfo(out PointF, out Region?)"/>: the world transformation
	/// of the current level with the translation of each saved level (containers and Save states) prepended.
	/// </summary>
	/// <returns>The cumulative transformation.</returns>
	private Matrix3x2 GetCumulativeTransform()
	{
		Matrix3x2 transform = this.TransformElementsCore;
		// Every saved level counts, Save states as well as containers (save-only, save-in-container).
		foreach ((MarshalByRefObject _, GraphicsContainer snapshot) in this.stateStack)
		{
			PointF offset = snapshot.TransformOffset;
			transform = Matrix3x2.CreateTranslation(offset.X, offset.Y) * transform;
		}

		return transform;
	}

	/// <summary>
	/// Returns the clip of <see cref="GetContextInfo(out PointF, out Region?)"/>: the clip drawing uses, containers
	/// included, in the current world coordinates.
	/// </summary>
	/// <returns>A new region.</returns>
	private Region GetCumulativeClip()
	{
		Region effective = this.EffectiveClip;

		// GDI+ returns an empty clip as an empty rectangle at the device origin, which the world mapping moves.
		Region clip = effective.IsEmpty() ? new Region(RectangleF.Empty) : effective.Clone();
		if (Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 inverse))
		{
			clip.Transform(inverse);
		}

		return clip;
	}

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="upperLeftSource">The point at the upper-left corner of the source rectangle.</param>
	/// <param name="upperLeftDestination">The point at the upper-left corner of the destination rectangle.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: there is no screen to copy from.</exception>
	public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize)
		=> this.CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, CopyPixelOperation.SourceCopy);

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="upperLeftSource">The point at the upper-left corner of the source rectangle.</param>
	/// <param name="upperLeftDestination">The point at the upper-left corner of the destination rectangle.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <param name="copyPixelOperation">How the source colors combine with the destination colors.</param>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: there is no screen to copy from.</exception>
	public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
		=> this.CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, copyPixelOperation);

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="sourceX">The x-coordinate of the point at the upper-left corner of the source rectangle.</param>
	/// <param name="sourceY">The y-coordinate of the point at the upper-left corner of the source rectangle.</param>
	/// <param name="destinationX">The x-coordinate of the point at the upper-left corner of the destination rectangle.</param>
	/// <param name="destinationY">The y-coordinate of the point at the upper-left corner of the destination rectangle.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: there is no screen to copy from.</exception>
	public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize)
		=> this.CopyFromScreen(sourceX, sourceY, destinationX, destinationY, blockRegionSize, CopyPixelOperation.SourceCopy);

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="sourceX">The x-coordinate of the point at the upper-left corner of the source rectangle.</param>
	/// <param name="sourceY">The y-coordinate of the point at the upper-left corner of the source rectangle.</param>
	/// <param name="destinationX">The x-coordinate of the point at the upper-left corner of the destination rectangle.</param>
	/// <param name="destinationY">The y-coordinate of the point at the upper-left corner of the destination rectangle.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <param name="copyPixelOperation">How the source colors combine with the destination colors.</param>
	/// <remarks>
	/// On Windows the copy goes through the device context of <see cref="GetHdc"/> and System.Drawing.Common's
	/// <c>CopyFromScreen</c>: the destination is in device pixels (the world transformation and clip do not apply), and
	/// the target must be a <see cref="Bitmap"/>. Elsewhere there is no screen and the call throws.
	/// </remarks>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: there is no screen to copy from.</exception>
	public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
	{
		this.ThrowIfDisposed();
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("CopyFromScreen needs a screen: it is supported only on Windows.");
		}

		SystemDrawingCommon.Require("CopyFromScreen");
		IntPtr hdc = this.GetHdc();
		try
		{
			CopyFromScreenCore(hdc, sourceX, sourceY, destinationX, destinationY, blockRegionSize, copyPixelOperation);
		}
		finally
		{
			this.ReleaseHdc(hdc);
		}
	}

	/// <summary>Copies from the screen to a device context through System.Drawing.Common.</summary>
	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void CopyFromScreenCore(IntPtr hdc, int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
	{
		using Gdi.Graphics native = Gdi.Graphics.FromHdc(hdc);
		native.CopyFromScreen(
			sourceX,
			sourceY,
			destinationX,
			destinationY,
			blockRegionSize,
			(Gdi.CopyPixelOperation)copyPixelOperation);
	}
}
