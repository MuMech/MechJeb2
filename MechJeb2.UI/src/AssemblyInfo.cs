using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MechJeb2.WebUI")] // the optional web page (its settings window uses EditUi)

// KSP loads this assembly after MechJeb2, and skips it with a line in the log when MechJeb2 is missing. The version is only a
// minimum, kept low on purpose: the DLLs of one build go together, which InstallChecker checks.
[assembly: KSPAssembly("MechJeb2.UI", 1, 0)]
[assembly: KSPAssemblyDependency("MechJeb2", 2, 0)]
