// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// Categories of <see cref="SvgWarning"/>.
/// </summary>
public enum SvgWarningKind
{
	/// <summary>A reference could not be resolved (missing id, denied or failed external resource).</summary>
	BrokenReference,

	/// <summary>A limit in <see cref="SvgLimits"/> was reached and content was skipped.</summary>
	LimitExceeded,

	/// <summary>An attribute or property value could not be parsed and was ignored.</summary>
	InvalidValue,

	/// <summary>A feature is not supported and was ignored.</summary>
	Unsupported,

	/// <summary>The document contains script. It is never executed, so dynamic content is missing.</summary>
	ContainsScript,

	/// <summary>A reference cycle was detected and broken.</summary>
	Cycle,
}

/// <summary>
/// A problem found while loading or rendering, which did not stop the operation.
/// </summary>
/// <param name="Kind">The category.</param>
/// <param name="Message">A human readable description.</param>
/// <param name="ElementId">The id (or tag name) of the element involved, if any.</param>
public sealed record SvgWarning(SvgWarningKind Kind, string Message, string? ElementId = null);
