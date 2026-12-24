using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 7: activa y desactiva las apps que se abren solas al encender el equipo.</summary>
internal static class Modulo7Inicio
{
    public const int Numero = 7;

    public static void Menu(Equipo equipo)
    {
        Consola.Linea("  Buscando las apps de inicio y cuál es tu antivirus...", ConsoleColor.DarkGray);
        Menu(equipo, AppsIntocables.Leer());
    }

    public static void Menu(Equipo equipo, AppsIntocables intocables)
    {
        while (true)
        {
            List<AppDeInicio> apps = Arranque.Listar();
            List<GrupoApp> abiertas = Procesos.Agrupar();
            Mostrar(apps, abiertas, intocables);
            if (apps.Count == 0) return;

            string? elegida = Consola.LeerOpcion("Escribe un número, T o 0");
            if (elegida is null or "" or "0") return;
            if (elegida == "T")
            {
                List<Ajuste> ajustes = apps
                    .Where(app => app.Habilitada && intocables.Motivo(app) is null)
                    .Select(app => Crear(app, activar: false, abiertas, preguntar: true))
                    .ToList();
                Motor.Ejecutar("APPS DE INICIO, UNA POR UNA", ajustes, [], equipo);
                return;
            }
            if (!int.TryParse(elegida, out int numero) || numero < 1 || numero > apps.Count)
            {
                Consola.Aviso("No conozco esa opción.");
                continue;
            }
            CambiarUna(apps[numero - 1], abiertas, intocables, equipo);
        }
    }

    private static void Mostrar(List<AppDeInicio> apps, List<GrupoApp> abiertas, AppsIntocables intocables)
    {
        Consola.Titulo(Catalogo.NombreDelModulo(Numero) + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
        if (apps.Count == 0)
        {
            Consola.Linea("  No hay ninguna.");
            return;
        }

        Consola.Parrafo("Desactivar una app no la desinstala ni la borra de la lista: solo deja de abrirse sola. Es el mismo " +
            "interruptor que usa el Administrador de tareas.");
        for (int i = 0; i < apps.Count; i++)
        {
            AppDeInicio app = apps[i];
            string? motivo = intocables.Motivo(app);
            string estado = !app.Habilitada ? "[desactivada]" : motivo is null ? "[se abre sola]" : "[se abre sola, no tocar]";
            Consola.Linea();
            Consola.Opcion((i + 1).ToString(), $"{app.Nombre}  {estado}");
            Consola.Parrafo($"{app.Origen} · {Memoria(app, abiertas)}", 9, ConsoleColor.DarkGray);
            if (app.Habilitada && motivo is not null) Consola.Parrafo($"No se apaga desde aquí: {motivo}.", 9, ConsoleColor.DarkGray);
        }
        Consola.Seccion("Qué puedes hacer");
        Consola.Opcion("Nº", "El número de una app: activarla o desactivarla");
        Consola.Opcion("T", "Ir una por una por las que se abren solas");
        Consola.Opcion("0", "Volver");
    }

    private static void CambiarUna(AppDeInicio app, List<GrupoApp> abiertas, AppsIntocables intocables, Equipo equipo)
    {
        bool activar = !app.Habilitada;
        // Volver a activar una app no tiene peligro, salvo que sea de la Tienda: esas no se pueden cambiar desde aquí.
        if ((!activar || app.Sitio is null) && intocables.Motivo(app) is string motivo)
        {
            Consola.Aviso($"{app.Nombre} no se toca: {motivo}.");
            if (app.Sitio is not null)
            {
                Consola.Parrafo("Si aun así quieres cambiarla, hazlo tú: Ctrl + Mayús + Esc > Aplicaciones de arranque.");
            }
            Consola.Pausa();
            return;
        }

        // Si es volver a como estaba al principio, mejor devolver la marca original, byte a byte, que escribir una parecida.
        Ajuste ajuste = Crear(app, activar, abiertas, preguntar: false);
        if (Reversion.SirveParaDejarla(ajuste.Cambios[0], activar)) Reversion.DeshacerCambio(ajuste.Cambios[0], equipo);
        else Motor.Ejecutar("APPS DE INICIO", [ajuste], [], equipo);
        Consola.Pausa();
    }

    /// <summary>
    /// Activa o desactiva esa app. La persona ya ha dicho que sí en la ventana. Es lo mismo que hace un número del menú,
    /// pero sin preguntar ni esperar a que se pulse una tecla.
    /// </summary>
    public static Resultado Cambiar(AppDeInicio app, List<GrupoApp> abiertas, AppsIntocables intocables, Equipo equipo)
    {
        bool activar = !app.Habilitada;
        // Las mismas reglas que en el menú: volver a activar no tiene peligro, salvo en las apps de la Tienda.
        if ((!activar || app.Sitio is null) && intocables.Motivo(app) is string motivo)
        {
            Consola.Aviso($"{app.Nombre} no se toca: {motivo}.");
            return Resultado.NoSeHaHecho;
        }

        // Si es volver a como estaba al principio, mejor devolver la marca original, byte a byte, que escribir una parecida.
        Ajuste ajuste = Crear(app, activar, abiertas, preguntar: false);
        if (Reversion.SirveParaDejarla(ajuste.Cambios[0], activar))
            return Reversion.DeshacerCambioSinPreguntar(ajuste.Cambios[0], equipo);
        Plan plan = Motor.Preparar("APPS DE INICIO", [ajuste], [], equipo);
        return Motor.AplicarPlan(plan, plan.Ajustes, []);
    }

    internal static Ajuste Crear(AppDeInicio app, bool activar, List<GrupoApp> abiertas, bool preguntar)
    {
        SitioDeInicio sitio = app.Sitio ?? throw new InvalidOperationException("las apps de la Tienda no se cambian desde aquí");
        string memoria = Memoria(app, abiertas);
        string paraQuien = sitio.DeUsuario ? "" : " Vale para todas las cuentas de este equipo.";
        return new Ajuste
        {
            Modulo = Numero,
            Titulo = activar ? $"Que {app.Nombre} se abra al encender" : $"Que {app.Nombre} no se abra al encender",
            Explicacion = activar
                ? "Volverá a abrirse sola la próxima vez que inicies sesión." + paraQuien
                : $"Sigue instalada y la puedes abrir tú. Ahora mismo: {memoria}.{paraQuien}",
            Perfiles = Perfil.Ninguno,
            Pregunta = _ => preguntar
                ? $"Ahora mismo: {memoria}. Si la apagas, no hará nada hasta que la abras tú: una de mensajes no te avisará y una " +
                    "de copias de seguridad no copiará."
                : null,
            Cambios = [new CambioArranque(sitio.DeUsuario, sitio.Grupo, app.Entrada, activar)],
        };
    }

    internal static string Memoria(AppDeInicio app, List<GrupoApp> abiertas)
    {
        List<GrupoApp> suyas = Procesos.DeUnaApp(app.Ejecutable, abiertas);
        if (suyas.Count == 0) return app.Ejecutable.Length == 0 ? "no sé cuánta memoria usa" : "no está abierta, así que no usa memoria";
        string texto = $"usa {Limpieza.Tamano(suyas.Sum(grupo => grupo.Bytes))} de RAM";
        long webView2 = suyas.Sum(grupo => grupo.BytesWebView2);
        return webView2 == 0 ? texto : $"{texto} ({Limpieza.Tamano(webView2)} en WebView2)";
    }
}
