/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Reflection;
using System.Runtime.InteropServices;

// Version information for an assembly consists of the following four values:
//
//      Major Version
//      Minor Version 
//      Build Number
//      Revision
//
// You can specify all the values or you can default the Build and Revision Numbers 
// by using the '*' as shown below:
[assembly: AssemblyVersion(ReleaseVersion.Number)]
[assembly: AssemblyFileVersion(ReleaseVersion.Number)]
[assembly: AssemblyInformationalVersion(ReleaseVersion.Number)]
[assembly: CLSCompliant(false)]

internal static class ReleaseVersion
{
	internal const string Number = "2.44.1";

	internal static bool IsNewer(string remote)
	{
		Version available;
		return Version.TryParse(remote?.Trim(), out available)
			&& available > typeof(ReleaseVersion).Assembly.GetName().Version;
	}
}
