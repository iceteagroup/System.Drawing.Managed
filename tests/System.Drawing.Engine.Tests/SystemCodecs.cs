// Copyright (c) Ice Tea Group LLC.

using Xunit.Sdk;

namespace System.Drawing.Engine.Tests;

/// <summary>
/// The codecs of the operating system (HEIC: libheif with an HEVC plugin on Linux, WIC with the HEIF and HEVC extensions
/// on Windows). A test that needs one is skipped where the system has none, unless the environment variable
/// <see cref="RequireVariable"/> is <c>true</c> (CI installs the codecs): then a missing codec fails the test.
/// Shared by the test projects that decode through the system.
/// </summary>
public static class SystemCodecs
{
	/// <summary>The environment variable that makes a missing system codec a test failure.</summary>
	public const string RequireVariable = "SDM_TEST_REQUIRE_SYSTEM_CODECS";

	/// <summary>Gets a value indicating whether the system codecs are required to be installed.</summary>
	public static bool Required
		=> string.Equals(Environment.GetEnvironmentVariable(RequireVariable)?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// The exception for a system codec that is not available: it fails the test when the codecs are required, else it
	/// reports the test as skipped.
	/// </summary>
	/// <param name="codec">The codec, such as "HEIC".</param>
	/// <param name="reason">The message of the <see cref="NotSupportedException"/>.</param>
	public static Exception Unavailable(string codec, string reason)
		=> Required
			? new XunitException($"{RequireVariable} is set but no system {codec} decoder is available: {reason}")
			: new Xunit.SkipException($"No {codec} decoder on this system: {reason}");
}
