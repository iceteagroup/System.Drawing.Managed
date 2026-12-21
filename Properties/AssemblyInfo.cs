// Copyright (c) Ice Tea Group LLC.

using System.Reflection;
using System.Runtime.InteropServices;

[assembly: CLSCompliant(true)]

// General Information about an assembly is controlled through the following
// set of attributes. Change these attribute values to modify the information
// associated with an assembly.
[assembly: AssemblyTitle("System.Drawing.Managed")]
[assembly: AssemblyDescription("System.Drawing.Managed")]
[assembly: AssemblyCompany("Ice Tea Group LLC")]
[assembly: AssemblyCopyright("Copyright (c) Ice Tea Group LLC")]

// Setting ComVisible to false makes the types in this assembly not visible
// to COM components.  If you need to access a type in this assembly from
// COM, set the ComVisible attribute to true on that type.
[assembly: ComVisible(false)]

// The metafile tests use internals (the WMF header parser and the player test hook).
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.Metafile.Tests, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]

// Version information for an assembly consists of the following four values:
//
//      Major Version
//      Minor Version
//      Build Number
//      Revision
//
// You can specify all the values or you can default the Build and Revision Numbers
// by using the '*' as shown below:
// [assembly: AssemblyVersion("1.0.*")]
[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.2.1.1")]

// Redundant suppressing of SA1413 for Rider.
[assembly:
	System.Diagnostics.CodeAnalysis.SuppressMessage(
		"StyleCop.CSharp.MaintainabilityRules",
		"SA1413:UseTrailingCommasInMultiLineInitializers",
		Justification = "Follows System.Drawing.Managed.ruleset")]

// The markup tests use internals (the parsers).
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.Markup.Tests, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]

// The font memory tests (tests/System.Drawing.FontMemory.Tests) check which font files are loaded and how; signed with
// itg-public.snk.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.FontMemory.Tests, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]

// The SVG renderer unit tests (tests/System.Drawing.Svg.Tests) test internal components; signed with itg-public.snk.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.Svg.Tests, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]

// The concurrency tests and stress runner (tests/System.Drawing.Concurrency.*) check the internal pools and play the
// test metafiles; signed with itg-public.snk.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.Concurrency.Tests, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.Concurrency.Stress, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]

// The WinForms API tests (tests/System.Drawing.WinForms.Tests) toggle the FractionalGridFitAdvances switch and check
// the font fallback chain and the BufferedGraphics buffer reuse; signed with itg-public.snk.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("System.Drawing.WinForms.Tests, PublicKey=0024000004800000140100000602000000240000525341310008000001000100b90d984e2702723ee1a509180609b94d6784648e28c79bc3e506971c8cccf5a0f027b6952886577a4f92fdd32a1a52b6af7d34fe8cf30df0e5f0f6044508c1ee48f4c7731c5abcb94ac326a8c4105de49c33459cade452a4703941eedc609cc4c32e83d0d76b0d837aad528abf734bc41f93ca9f0abc376fece7887a09086ec74eed17a57ed9b99bc8f6fe0f4ba418f0e348e4aca5e273a63d95743d0306447a9f2f91aefecb86d1fae1bd0491b81f56fc3cbb280775aa9a0e776a0d1648fc06d8761104480ce1f2c85c7657786f2648488cb4ab5c506421ec9130200b58f39a66012e864c87c93c50462663d292c8713bc3106c8e752d20a3e7bf83c10473c0")]
