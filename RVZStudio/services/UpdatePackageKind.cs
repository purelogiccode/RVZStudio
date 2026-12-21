namespace RVZStudio.services;

/// <summary>Kind of package downloaded for an automatic update.</summary>
internal enum UpdatePackageKind
{
    WindowsPortableZip,
    WindowsSetup,
    LinuxAppImage,
    LinuxTarGz,
    MacOsDmg
}
