using System.Security.AccessControl;
using System.Security.Principal;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// La carpeta del respaldo y del registro de actividad. Todos pueden leerla, pero solo un administrador puede escribir
/// en ella: si no, otra cuenta del equipo podría cambiar el respaldo y este programa lo aplicaría con permisos de
/// administrador.
/// </summary>
internal static class CarpetaDatos
{
    /// <summary>Por qué no se puede usar la carpeta, o null si está lista. Sin carpeta no hay respaldo ni cambios.</summary>
    public static string? Problema { get; private set; }

    /// <summary>Crea la carpeta si hace falta y se asegura de que es de fiar. Se llama una vez, al abrir el programa.</summary>
    public static void Preparar()
    {
        try
        {
            Problema = Revisar(new DirectoryInfo(Rutas.Datos));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Problema = $"No puedo usar la carpeta {Rutas.Datos}, donde va el respaldo: {e.Message}";
        }
    }

    private static string? Revisar(DirectoryInfo carpeta)
    {
        DirectorySecurity permisos = CrearPermisos();
        if (!carpeta.Exists) carpeta.Create(permisos);
        carpeta.Refresh();

        // Otra cuenta podría haberla creado antes, o haber puesto un enlace en su lugar, para decidir dónde se escribe.
        bool esUnEnlace = carpeta.Attributes.HasFlag(FileAttributes.ReparsePoint);
        IdentityReference? propietario = carpeta
            .GetAccessControl(AccessControlSections.Owner)
            .GetOwner(typeof(SecurityIdentifier));
        if (esUnEnlace || !EsDeFiar(propietario))
        {
            return $"La carpeta {carpeta.FullName} no la ha creado un administrador. Por seguridad no la uso: " +
                "bórrala y vuelve a abrir el programa.";
        }

        carpeta.SetAccessControl(permisos);
        return null;
    }

    private static bool EsDeFiar(IdentityReference? propietario) =>
        propietario is SecurityIdentifier sid
        && (sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || sid.IsWellKnown(WellKnownSidType.LocalSystemSid));

    private static DirectorySecurity CrearPermisos()
    {
        var administradores = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var permisos = new DirectorySecurity();
        permisos.SetOwner(administradores);
        permisos.SetAccessRuleProtection(isProtected: true, preserveInheritance: false); // No hereda los de ProgramData.
        Permitir(permisos, administradores, FileSystemRights.FullControl);
        Permitir(permisos, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl);
        Permitir(permisos, new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute);
        return permisos;
    }

    private static void Permitir(DirectorySecurity permisos, SecurityIdentifier quien, FileSystemRights que) =>
        permisos.AddAccessRule(new FileSystemAccessRule(quien, que,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
}
