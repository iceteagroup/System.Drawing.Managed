// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging
{
	/// <summary>
	/// Contains information about how bitmap and metafile colors are manipulated during rendering.
	/// </summary>
	/// <remarks>
	/// Like GDI+, the settings are kept per <see cref="Imaging.ColorAdjustType"/> category. The settings of the
	/// <see cref="ColorAdjustType.Default"/> category apply to every category that has no settings of its own.
	/// </remarks>
	public sealed class ImageAttributes : ICloneable, IDisposable
	{
		private readonly Category[] categories;

		/// <summary>
		/// Initializes a new instance of the <see cref="ImageAttributes" /> class.
		/// </summary>
		public ImageAttributes()
		{
			this.categories = new Category[(int)ColorAdjustType.Count];
			for (int i = 0; i < this.categories.Length; i++)
			{
				this.categories[i] = new Category();
			}

			// GDI+ initializes the wrap mode of new image attributes to WrapModeClamp with a transparent color.
			this.WrapMode = WrapMode.Clamp;
			this.WrapColor = Color.Empty;
		}

		private ImageAttributes(ImageAttributes other)
		{
			this.categories = new Category[other.categories.Length];
			for (int i = 0; i < this.categories.Length; i++)
			{
				this.categories[i] = other.categories[i].Clone();
			}

			this.WrapMode = other.WrapMode;
			this.WrapColor = other.WrapColor;
		}

		/// <summary>
		/// Gets the wrap mode used when an image is drawn and the source rectangle exceeds the image.
		/// </summary>
		internal WrapMode WrapMode { get; private set; }

		/// <summary>
		/// Gets the color of the pixels outside the image when <see cref="WrapMode"/> is <see cref="WrapMode.Clamp"/>.
		/// </summary>
		internal Color WrapColor { get; private set; }

		/// <summary>
		/// Clears the color key (transparency range) for a specified category.
		/// </summary>
		/// <param name="type">An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the color key is cleared.</param>
		public void ClearColorKey(ColorAdjustType type)
			=> this.GetCategory(type).ColorKey = null;

		/// <summary>
		/// Releases all resources used by this <see cref="ImageAttributes" /> object.
		/// </summary>
		public void Dispose()
		{
		}

		/// <summary>
		/// Creates an exact copy of this <see cref="ImageAttributes" /> object.
		/// </summary>
		/// <returns>The <see cref="ImageAttributes" /> object this class creates, cast as an object.</returns>
		public object Clone()
			=> new ImageAttributes(this);

		/// <summary>
		/// Sets the color-adjustment matrix for the default category.
		/// </summary>
		/// <param name="newColorMatrix">The color-adjustment matrix.</param>
		public void SetColorMatrix(ColorMatrix newColorMatrix)
			=> this.SetColorMatrix(newColorMatrix, ColorMatrixFlag.Default);

		/// <summary>
		/// Sets the color-adjustment matrix for the default category.
		/// </summary>
		/// <param name="newColorMatrix">The color-adjustment matrix.</param>
		/// <param name="flags">
		/// An element of <see cref="ColorMatrixFlag" /> that specifies the type of image and color that will be
		/// affected by the color-adjustment matrix.
		/// </param>
		public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag flags)
			=> this.SetColorMatrix(newColorMatrix, flags, ColorAdjustType.Default);

		/// <summary>
		/// Sets the color-adjustment matrix for a specified category.
		/// </summary>
		/// <param name="newColorMatrix">The color-adjustment matrix.</param>
		/// <param name="mode">
		/// An element of <see cref="ColorMatrixFlag" /> that specifies the type of image and color that will be
		/// affected by the color-adjustment matrix.
		/// </param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the color-adjustment
		/// matrix is set.
		/// </param>
		public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag mode, ColorAdjustType type)
			=> this.SetColorMatrices(newColorMatrix, null, mode, type);

		/// <summary>
		/// Clears the color-adjustment matrix for the default category.
		/// </summary>
		public void ClearColorMatrix()
			=> this.ClearColorMatrix(ColorAdjustType.Default);

		/// <summary>
		/// Clears the color-adjustment matrix for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the color-adjustment
		/// matrix is cleared.</param>
		public void ClearColorMatrix(ColorAdjustType type)
		{
			Category category = this.GetCategory(type);
			category.ColorMatrix = null;
			category.GrayMatrix = null;
			category.ColorMatrixFlags = ColorMatrixFlag.Default;
		}

		/// <summary>
		/// Sets the color-adjustment matrix and the grayscale-adjustment matrix for the default category.
		/// </summary>
		/// <param name="newColorMatrix">The color-adjustment matrix.</param>
		/// <param name="grayMatrix">The grayscale-adjustment matrix.</param>
		public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix)
			=> this.SetColorMatrices(newColorMatrix, grayMatrix, ColorMatrixFlag.Default);

		/// <summary>
		/// Sets the color-adjustment matrix and the grayscale-adjustment matrix for the default category.
		/// </summary>
		/// <param name="newColorMatrix">The color-adjustment matrix.</param>
		/// <param name="grayMatrix">The grayscale-adjustment matrix.</param>
		/// <param name="flags">
		/// An element of <see cref="ColorMatrixFlag" /> that specifies the type of image and color that will
		/// be affected by the color-adjustment and grayscale-adjustment matrices.
		/// </param>
		public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag flags)
			=> this.SetColorMatrices(newColorMatrix, grayMatrix, flags, ColorAdjustType.Default);

		/// <summary>
		/// Sets the color-adjustment matrix and the grayscale-adjustment matrix for a specified category.
		/// </summary>
		/// <param name="newColorMatrix">The color-adjustment matrix.</param>
		/// <param name="grayMatrix">The grayscale-adjustment matrix.</param>
		/// <param name="mode">
		/// An element of <see cref="ColorMatrixFlag" /> that specifies the type of image and color that will
		/// be affected by the color-adjustment and grayscale-adjustment matrices.
		/// </param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the
		/// color-adjustment and grayscale-adjustment matrices are set.
		/// </param>
		public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag mode, ColorAdjustType type)
		{
			if (newColorMatrix is null)
			{
				// System.Drawing.Common 8.0 passes it to GDI+, which reports InvalidParameter (ArgumentException);
				// 9.0 throws ArgumentNullException (goldens imageattributes/invalid).
#if NET9_0_OR_GREATER
				throw new ArgumentNullException(nameof(newColorMatrix));
#else
				throw new ArgumentException("Parameter is not valid.", nameof(newColorMatrix));
#endif
			}

			if (mode is not ColorMatrixFlag.Default and not ColorMatrixFlag.SkipGrays and not ColorMatrixFlag.AltGrays)
			{
				throw new ArgumentException("Invalid color matrix flag.", nameof(mode));
			}

			if (mode == ColorMatrixFlag.AltGrays && grayMatrix is null)
			{
				throw new ArgumentException("A grayscale matrix is required with ColorMatrixFlag.AltGrays.", nameof(grayMatrix));
			}

			// GDI+ copies the matrices.
			Category category = this.GetCategory(type);
			category.ColorMatrix = new ColorMatrix(newColorMatrix);
			category.GrayMatrix = grayMatrix is null ? null : new ColorMatrix(grayMatrix);
			category.ColorMatrixFlags = mode;
		}

		/// <summary>
		/// Sets the threshold (transparency range) for the default category.
		/// </summary>
		/// <param name="threshold">A real number that specifies the threshold value.</param>
		public void SetThreshold(float threshold)
			=> this.SetThreshold(threshold, ColorAdjustType.Default);

		/// <summary>
		/// Sets the threshold (transparency range) for a specified category.
		/// </summary>
		/// <param name="threshold">
		/// A threshold value from 0.0 to 1.0 that is used as a breakpoint to sort colors that will be mapped to either
		/// a maximum or a minimum value.
		/// </param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the color
		/// threshold is set.
		/// </param>
		public void SetThreshold(float threshold, ColorAdjustType type)
		{
			if (threshold < 0F || threshold > 1F)
			{
				throw new ArgumentOutOfRangeException(nameof(threshold), "Threshold must be between 0.0 and 1.0.");
			}

			this.GetCategory(type).Threshold = threshold;
		}

		/// <summary>
		/// Clears the threshold value for the default category.
		/// </summary>
		public void ClearThreshold()
			=> this.ClearThreshold(ColorAdjustType.Default);

		/// <summary>
		/// Clears the threshold value for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the threshold
		/// is cleared.
		/// </param>
		public void ClearThreshold(ColorAdjustType type)
			=> this.GetCategory(type).Threshold = null;

		/// <summary>
		/// Sets the gamma value for the default category.
		/// </summary>
		/// <param name="gamma">The gamma correction value.</param>
		public void SetGamma(float gamma)
			=> this.SetGamma(gamma, ColorAdjustType.Default);

		/// <summary>
		/// Sets the gamma value for a specified category.
		/// </summary>
		/// <param name="gamma">The gamma correction value.</param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the threshold
		/// is cleared.
		/// </param>
		public void SetGamma(float gamma, ColorAdjustType type)
		{
			if (gamma <= 0F || float.IsNaN(gamma))
			{
				throw new ArgumentException("Parameter is not valid.", nameof(gamma));
			}

			this.GetCategory(type).Gamma = gamma;
		}

		/// <summary>
		/// Disables gamma correction for the default category.
		/// </summary>
		public void ClearGamma()
			=> this.ClearGamma(ColorAdjustType.Default);

		/// <summary>
		/// Disables gamma correction for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which gamma correction is
		/// disabled.
		/// </param>
		public void ClearGamma(ColorAdjustType type)
			=> this.GetCategory(type).Gamma = null;

		/// <summary>
		/// Turns off color adjustment for the default category. You can call the <see cref="ClearNoOp()" /> method to
		/// reinstate the color-adjustment settings that were in place before the call to the <see cref="SetNoOp()" /> method.
		/// </summary>
		public void SetNoOp()
			=> this.SetNoOp(ColorAdjustType.Default);

		/// <summary>
		/// Turns off color adjustment for a specified category.
		/// You can call the <see cref="ClearNoOp()" /> method to reinstate the color-adjustment settings that were
		/// in place before the call to the <see cref="SetNoOp()" /> method.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for
		/// which color correction is turned off.
		/// </param>
		public void SetNoOp(ColorAdjustType type)
			=> this.GetCategory(type).NoOp = true;

		/// <summary>
		/// Clears the <see langword="NoOp" /> setting for the default category.
		/// </summary>
		public void ClearNoOp()
			=> this.ClearNoOp(ColorAdjustType.Default);

		/// <summary>
		/// Clears the <see langword="NoOp" /> setting for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the
		/// <see langword="NoOp" /> setting is cleared.</param>
		public void ClearNoOp(ColorAdjustType type)
			=> this.GetCategory(type).NoOp = false;

		/// <summary>
		/// Sets the color key for the default category.
		/// </summary>
		/// <param name="colorLow">The low color-key value.</param>
		/// <param name="colorHigh">The high color-key value.</param>
		public void SetColorKey(Color colorLow, Color colorHigh)
			=> this.SetColorKey(colorLow, colorHigh, ColorAdjustType.Default);

		/// <summary>
		/// Sets the color key (transparency range) for a specified category.
		/// </summary>
		/// <param name="colorLow">The low color-key value.</param>
		/// <param name="colorHigh">The high color-key value.</param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the color key is set.
		/// </param>
		public void SetColorKey(Color colorLow, Color colorHigh, ColorAdjustType type)
			=> this.GetCategory(type).ColorKey = (colorLow, colorHigh);

		/// <summary>
		/// Clears the color key (transparency range) for the default category.
		/// </summary>
		public void ClearColorKey()
			=> this.ClearColorKey(ColorAdjustType.Default);

		/// <summary>
		/// Sets the CMYK (cyan-magenta-yellow-black) output channel for the default category.
		/// </summary>
		/// <param name="flags">An element of <see cref="ColorChannelFlag" /> that specifies the output channel.</param>
		public void SetOutputChannel(ColorChannelFlag flags)
			=> this.SetOutputChannel(flags, ColorAdjustType.Default);

		/// <summary>
		/// Sets the CMYK (cyan-magenta-yellow-black) output channel for a specified category.
		/// </summary>
		/// <param name="flags">An element of <see cref="ColorChannelFlag" /> that specifies the output channel.</param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the output channel is set.
		/// </param>
		public void SetOutputChannel(ColorChannelFlag flags, ColorAdjustType type)
			=> this.GetCategory(type).OutputChannel = flags;

		/// <summary>
		/// Clears the CMYK (cyan-magenta-yellow-black) output channel setting for the default category.
		/// </summary>
		public void ClearOutputChannel()
			=> this.ClearOutputChannel(ColorAdjustType.Default);

		/// <summary>
		/// Clears the (cyan-magenta-yellow-black) output channel setting for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the output channel
		/// setting is cleared.
		/// </param>
		public void ClearOutputChannel(ColorAdjustType type)
			=> this.GetCategory(type).OutputChannel = null;

		/// <summary>
		/// Sets the output channel color-profile file for the default category.
		/// </summary>
		/// <param name="colorProfileFilename">
		/// The path name of a color-profile file.
		/// If the color-profile file is in the %SystemRoot%\System32\Spool\Drivers\Color directory, this parameter
		/// can be the file name. Otherwise, this parameter must be the fully qualified path name.
		/// </param>
		public void SetOutputChannelColorProfile(string colorProfileFilename)
			=> this.SetOutputChannelColorProfile(colorProfileFilename, ColorAdjustType.Default);

		/// <summary>
		/// Sets the output channel color-profile file for a specified category.
		/// </summary>
		/// <param name="colorProfileFilename">The path name of a color-profile file.
		/// If the color-profile file is in the %SystemRoot%\System32\Spool\Drivers\Color directory, this parameter
		/// can be the file name. Otherwise, this parameter must be the fully qualified path name.
		/// </param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the output channel
		/// color-profile file is set.
		/// </param>
		/// <remarks>
		/// The profile is not read and does not change the colors: the output channels are always those without a profile,
		/// and a missing file is not reported. As in GDI+, a category with a profile no longer uses the settings of
		/// <see cref="ColorAdjustType.Default"/>.
		/// </remarks>
		public void SetOutputChannelColorProfile(string colorProfileFilename, ColorAdjustType type)
		{
			// System.Drawing does the same: it throws for a null, empty or invalid path.
			_ = IO.Path.GetFullPath(colorProfileFilename);
			this.GetCategory(type).OutputChannelProfile = colorProfileFilename;
		}

		/// <summary>
		/// Clears the output channel color profile setting for the default category.
		/// </summary>
		public void ClearOutputChannelColorProfile()
			=> this.ClearOutputChannelColorProfile(ColorAdjustType.Default);

		/// <summary>
		/// Clears the output channel color profile setting for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of<see cref="Imaging.ColorAdjustType" /> that specifies the category for which the output channel
		/// profile setting is cleared.
		/// </param>
		public void ClearOutputChannelColorProfile(ColorAdjustType type)
			=> this.GetCategory(type).OutputChannelProfile = null;

		/// <summary>
		/// Sets the color-remap table for the default category.
		/// </summary>
		/// <param name="map">
		/// An array of color pairs of type <see cref="ColorMap"/>. Each color pair contains an existing color
		/// (the first value) and the color that it will be mapped to (the second value).
		/// </param>
		public void SetRemapTable(ColorMap[] map)
			=> this.SetRemapTable(map, ColorAdjustType.Default);

		/// <summary>
		/// Sets the color-remap table for the default category.
		/// </summary>
		/// <param name="map">
		/// An array of color pairs of type <see cref="ColorMap"/>. Each color pair contains an existing color
		/// (the first value) and the color that it will be mapped to (the second value).
		/// </param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType"/> that specifies the category for which the color-remap table is set.
		/// </param>
		public void SetRemapTable(ColorMap[] map, ColorAdjustType type)
		{
			Arguments.ThrowIfNull(map);

			// GDI+ copies the color pairs.
			this.GetCategory(type).RemapTable = map.Select(m => new ColorMap { OldColor = m.OldColor, NewColor = m.NewColor }).ToArray();
		}

		/// <summary>
		/// Sets the color-remap table for the default category (System.Drawing.Common 9 API, also available on net8.0).
		/// </summary>
		/// <param name="map">The color pairs: each existing color and the color it is mapped to.</param>
		public void SetRemapTable(params ReadOnlySpan<ColorMap> map)
			=> this.SetRemapTable(ColorAdjustType.Default, map);

		/// <summary>
		/// Sets the color-remap table for the default category (System.Drawing.Common 9 API, also available on net8.0).
		/// </summary>
		/// <param name="map">The color pairs: each existing color and the color it is mapped to.</param>
		public void SetRemapTable(params ReadOnlySpan<(Color OldColor, Color NewColor)> map)
			=> this.SetRemapTable(ColorAdjustType.Default, map);

		/// <summary>
		/// Sets the color-remap table for a category (System.Drawing.Common 9 API, also available on net8.0).
		/// </summary>
		/// <param name="type">The category for which the color-remap table is set.</param>
		/// <param name="map">The color pairs: each existing color and the color it is mapped to.</param>
		/// <remarks>The same as <see cref="SetRemapTable(ColorMap[], ColorAdjustType)"/>: the pairs are copied.</remarks>
		public void SetRemapTable(ColorAdjustType type, params ReadOnlySpan<ColorMap> map)
		{
			var copy = new ColorMap[map.Length];
			for (int i = 0; i < map.Length; i++)
			{
				ColorMap entry = map[i];
				copy[i] = new ColorMap { OldColor = entry.OldColor, NewColor = entry.NewColor };
			}

			this.GetCategory(type).RemapTable = copy;
		}

		/// <summary>
		/// Sets the color-remap table for a category (System.Drawing.Common 9 API, also available on net8.0).
		/// </summary>
		/// <param name="type">The category for which the color-remap table is set.</param>
		/// <param name="map">The color pairs: each existing color and the color it is mapped to.</param>
		/// <remarks>The same as <see cref="SetRemapTable(ColorMap[], ColorAdjustType)"/>: the pairs are copied.</remarks>
		public void SetRemapTable(ColorAdjustType type, params ReadOnlySpan<(Color OldColor, Color NewColor)> map)
		{
			var copy = new ColorMap[map.Length];
			for (int i = 0; i < map.Length; i++)
			{
				copy[i] = new ColorMap { OldColor = map[i].OldColor, NewColor = map[i].NewColor };
			}

			this.GetCategory(type).RemapTable = copy;
		}

		/// <summary>
		/// Sets the brush color-remap table (System.Drawing.Common 9 API, also available on net8.0).
		/// </summary>
		/// <param name="map">The color pairs: each existing color and the color it is mapped to.</param>
		public void SetBrushRemapTable(params ReadOnlySpan<ColorMap> map)
			=> this.SetRemapTable(ColorAdjustType.Brush, map);

		/// <summary>
		/// Sets the brush color-remap table (System.Drawing.Common 9 API, also available on net8.0).
		/// </summary>
		/// <param name="map">The color pairs: each existing color and the color it is mapped to.</param>
		public void SetBrushRemapTable(params ReadOnlySpan<(Color OldColor, Color NewColor)> map)
			=> this.SetRemapTable(ColorAdjustType.Brush, map);

		/// <summary>
		/// Clears the color-remap table for the default category.
		/// </summary>
		public void ClearRemapTable()
			=> this.ClearRemapTable(ColorAdjustType.Default);

		/// <summary>
		/// Clears the color-remap table for a specified category.
		/// </summary>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category for which the remap table is cleared.
		/// </param>
		public void ClearRemapTable(ColorAdjustType type)
			=> this.GetCategory(type).RemapTable = null;

		/// <summary>
		/// Sets the brush remap table.
		/// </summary>
		/// <param name="map">An array of color pairs of type <see cref="ColorMap"/>.</param>
		public void SetBrushRemapTable(ColorMap[] map)
			=> this.SetRemapTable(map, ColorAdjustType.Brush);

		/// <summary>
		/// Clears the brush color-remap table of this <see cref="ImageAttributes" /> object.
		/// </summary>
		public void ClearBrushRemapTable()
			=> this.ClearRemapTable(ColorAdjustType.Brush);

		/// <summary>
		/// Sets the wrap mode that is used to decide how to tile a texture across a shape, or at shape boundaries.
		/// A texture is tiled across a shape to fill it in when the texture is smaller than the shape it is filling.
		/// </summary>
		/// <param name="mode">
		/// An element of <see cref="Drawing2D.WrapMode" /> that specifies how repeated copies of an image are used
		/// to tile an area.
		/// </param>
		public void SetWrapMode(WrapMode mode)
			=> this.SetWrapMode(mode, Color.Empty);

		/// <summary>
		/// Sets the wrap mode and color used to decide how to tile a texture across a shape, or at shape boundaries.
		/// A texture is tiled across a shape to fill it in when the texture is smaller than the shape it is filling.
		/// </summary>
		/// <param name="mode">
		/// An element of <see cref="Drawing2D.WrapMode" /> that specifies how repeated copies of an image are used
		/// to tile an area.
		/// </param>
		/// <param name="color">
		/// An <see cref="ImageAttributes" /> object that specifies the color of pixels outside of a rendered image.
		/// This color is visible if the mode parameter is set to <see cref="WrapMode.Clamp" /> and the source rectangle
		/// passed to <see cref="Graphics.DrawImage(Image, Rectangle)" /> is larger than the image itself.
		/// </param>
		public void SetWrapMode(WrapMode mode, Color color)
			=> this.SetWrapMode(mode, color, false);

		/// <summary>
		/// Sets the wrap mode and color used to decide how to tile a texture across a shape, or at shape boundaries.
		/// A texture is tiled across a shape to fill it in when the texture is smaller than the shape it is filling.
		/// </summary>
		/// <param name="mode">
		/// An element of <see cref="Drawing2D.WrapMode" /> that specifies how repeated copies of an image are used
		/// to tile an area.
		/// </param>
		/// <param name="color">
		/// An <see cref="ImageAttributes" /> object that specifies the color of pixels outside of a rendered image.
		/// This color is visible if the mode parameter is set to <see cref="WrapMode.Clamp" /> and the source rectangle
		/// passed to <see cref="Graphics.DrawImage(Image, Rectangle)" /> is larger than the image itself.
		/// </param>
		/// <param name="clamp">This parameter has no effect. Set it to <see langword="false" />.</param>
		public void SetWrapMode(WrapMode mode, Color color, bool clamp)
		{
			// The 'clamp' parameter is ignored.
			this.WrapMode = mode;
			this.WrapColor = color;
		}

		/// <summary>
		/// Adjusts the colors in a palette according to the adjustment settings of a specified category.
		/// </summary>
		/// <param name="palette">
		/// A <see cref="ColorPalette" /> that on input contains the palette to be adjusted, and on output contains the
		/// adjusted palette.
		/// </param>
		/// <param name="type">
		/// An element of <see cref="Imaging.ColorAdjustType" /> that specifies the category whose adjustment settings will be
		/// applied to the palette.
		/// </param>
		public void GetAdjustedPalette(ColorPalette palette, ColorAdjustType type)
		{
			Arguments.ThrowIfNull(palette, nameof(palette));

#if NET9_0_OR_GREATER
			// System.Drawing.Common 9.0 leaves the palette unchanged: GDI+ adjusts a native copy of the entries, which
			// 9.0 does not copy back into the ColorPalette (goldens imageattributes/adjusted-palette: entry 0 stays
			// #FF000000 where 8.0 reports #FF800000). Only the arguments are checked.
			_ = this.GetColorAdjuster(type);
#else
			ColorTransform? adjuster = this.GetColorAdjuster(type);
			if (adjuster is null)
			{
				return;
			}

			for (int i = 0; i < palette.Entries.Length; i++)
			{
				ref Color entry = ref palette.Entries[i];
				entry = Color.FromArgb(unchecked((int)adjuster.Apply(unchecked((uint)entry.ToArgb()))));
			}
#endif
		}

		/// <summary>
		/// Returns the color adjustments that apply to the specified category, or <see langword="null"/> when the
		/// colors are not adjusted.
		/// </summary>
		/// <param name="type">The category of the object being rendered.</param>
		/// <returns>The engine <see cref="ColorTransform"/>, or <see langword="null"/>.</returns>
		internal ColorTransform? GetColorAdjuster(ColorAdjustType type)
		{
			Category category = this.GetCategory(type);

			// The default settings apply to every category that has no settings of its own.
			if (!category.HasSettings)
			{
				category = this.categories[(int)ColorAdjustType.Default];
			}

			if (category.NoOp)
			{
				return null;
			}

			bool identityMatrix = category.ColorMatrix is null || (IsIdentity(category.ColorMatrix) && category.ColorMatrixFlags != ColorMatrixFlag.AltGrays);
			if (identityMatrix && category.ColorKey is null && category.RemapTable is not { Length: > 0 }
				&& category.Threshold is null && (category.Gamma is null || category.Gamma == 1F) && category.OutputChannel is null)
			{
				return null;
			}

			Dictionary<uint, uint>? remap = null;
			if (category.RemapTable is { Length: > 0 } table)
			{
				remap = [];
				foreach (ColorMap map in table)
				{
					// GDI+ uses the first pair of a color that is in the table twice.
					uint old = unchecked((uint)map.OldColor.ToArgb());
					if (!remap.ContainsKey(old))
					{
						remap.Add(old, unchecked((uint)map.NewColor.ToArgb()));
					}
				}
			}

			return new ColorTransform(
				remap,
				category.ColorKey is not null,
				category.ColorKey is { } low ? unchecked((uint)low.Low.ToArgb()) : 0,
				category.ColorKey is { } high ? unchecked((uint)high.High.ToArgb()) : 0,
				category.ColorMatrix is null ? null : ToArray(category.ColorMatrix),
				category.GrayMatrix is null ? null : ToArray(category.GrayMatrix),
				(ColorMatrixFlagKind)category.ColorMatrixFlags,
				category.Gamma,
				category.Threshold,
				category.OutputChannel is { } channel ? (ColorChannelKind)channel : null);
		}

		private static float[] ToArray(ColorMatrix matrix)
		{
			float[] result = new float[25];
			for (int row = 0; row < 5; row++)
			{
				for (int column = 0; column < 5; column++)
				{
					result[(row * 5) + column] = matrix[row, column];
				}
			}

			return result;
		}

		private static bool IsIdentity(ColorMatrix matrix)
		{
			for (int row = 0; row < 5; row++)
			{
				for (int column = 0; column < 4; column++)
				{
					if (matrix[row, column] != (row == column ? 1F : 0F))
					{
						return false;
					}
				}
			}

			return true;
		}

		private Category GetCategory(ColorAdjustType type)
		{
			if (type < ColorAdjustType.Default || type >= ColorAdjustType.Count)
			{
				throw new ArgumentException("Invalid color adjust type.", nameof(type));
			}

			return this.categories[(int)type];
		}

		/// <summary>
		/// The adjustment settings of one <see cref="Imaging.ColorAdjustType"/> category.
		/// </summary>
		private sealed class Category
		{
			public bool NoOp { get; set; }

			public ColorMatrix? ColorMatrix { get; set; }

			public ColorMatrix? GrayMatrix { get; set; }

			public ColorMatrixFlag ColorMatrixFlags { get; set; }

			public float? Threshold { get; set; }

			public float? Gamma { get; set; }

			public (Color Low, Color High)? ColorKey { get; set; }

			public ColorMap[]? RemapTable { get; set; }

			public ColorChannelFlag? OutputChannel { get; set; }

			public string? OutputChannelProfile { get; set; }

			public bool HasSettings
				=> this.NoOp
				|| this.ColorMatrix is not null
				|| this.Threshold is not null
				|| this.Gamma is not null
				|| this.ColorKey is not null
				|| this.RemapTable is not null
				|| this.OutputChannel is not null
				|| this.OutputChannelProfile is not null;

			public Category Clone()
				=> new()
				{
					NoOp = this.NoOp,
					ColorMatrix = this.ColorMatrix is null ? null : new ColorMatrix(this.ColorMatrix),
					GrayMatrix = this.GrayMatrix is null ? null : new ColorMatrix(this.GrayMatrix),
					ColorMatrixFlags = this.ColorMatrixFlags,
					Threshold = this.Threshold,
					Gamma = this.Gamma,
					ColorKey = this.ColorKey,
					RemapTable = this.RemapTable?.Select(m => new ColorMap { OldColor = m.OldColor, NewColor = m.NewColor }).ToArray(),
					OutputChannel = this.OutputChannel,
					OutputChannelProfile = this.OutputChannelProfile,
				};
		}
	}
}
