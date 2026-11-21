// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>Facts about a decoded JPEG file that GDI+ does not expose as pixels or properties.</summary>
/// <param name="Progressive">Whether the frame is progressive (SOF2).</param>
/// <param name="ColorSpace">The colour model of the components.</param>
/// <param name="SamplingFactors">The H×V sampling factors per component, e.g. "2x2,1x1,1x1".</param>
/// <param name="HadErrors">Whether corrupt or missing entropy-coded data was met (the image may be partly grey).</param>
/// <param name="Comment">The first COM segment, or <c>null</c>.</param>
internal sealed record JpegInfo(bool Progressive, JpegColorSpace ColorSpace, string SamplingFactors, bool HadErrors, string? Comment);
