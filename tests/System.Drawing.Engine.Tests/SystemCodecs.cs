// Copyright (c) Ice Tea Group LLC.

using Xunit.Abstractions;
using Xunit.Sdk;

namespace System.Drawing.Engine.Tests;

/// <summary>
/// The codecs of the operating system (HEIC: libheif with an HEVC plugin on Linux, WIC with the HEIF and HEVC extensions
/// on Windows). A test that needs one returns early where the system has none, unless the environment variable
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
	/// Reports that a system codec is not available: fails the test when the codecs are required, else writes the reason
	/// to the test output so that the caller can return.
	/// </summary>
	/// <param name="codec">The codec, such as "HEIC".</param>
	/// <param name="reason">The message of the <see cref="NotSupportedException"/>.</param>
	/// <param name="output">The test output.</param>
	public static void Unavailable(string codec, string reason, ITestOutputHelper output)
	{
		if (Required)
		{
			throw new XunitException($"{RequireVariable} is set but no system {codec} decoder is available: {reason}");
		}

		output.WriteLine($"No {codec} decoder on this system: {reason}");
	}
}
