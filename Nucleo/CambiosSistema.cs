namespace MiOptimizadorWin11.Nucleo;

/// <summary>Deshabilita un servicio y lo para.</summary>
internal sealed class CambioServicio : Cambio
{
    private readonly string _servicio;

    public CambioServicio(string servicio)
        : base("Servicio", "servicio:" + servicio, "Servicio " + servicio)
    {
        _servicio = servicio;
    }

    public override EntradaRespaldo Capturar()
    {
        EntradaRespaldo entrada = NuevaEntrada();
        EstadoServicio? estado = Plataforma.Servicios.Leer(_servicio);
        if (estado is null) return entrada;
        entrada.Existia = true;
        entrada.InicioServicio = estado.Inicio;
        entrada.InicioRetrasado = estado.Retrasado;
        entrada.EstabaEnMarcha = estado.EnMarcha;
        return entrada;
    }

    public override bool ExisteAqui(EntradaRespaldo actual) => actual.Existia;

    public override bool DesaparecioDeWindows(EntradaRespaldo actual) => !actual.Existia;

    public override bool YaAplicado(EntradaRespaldo actual) => actual.InicioServicio == TipoInicio.Deshabilitado;

    public override string Describir(EntradaRespaldo estado)
    {
        string inicio = estado.InicioServicio switch
        {
            TipoInicio.Automatico => estado.InicioRetrasado == true ? "automático (inicio retrasado)" : "automático",
            TipoInicio.Manual => "manual",
            TipoInicio.Deshabilitado => "deshabilitado",
            _ => "desconocido",
        };
        return estado.EstabaEnMarcha == true ? inicio + ", en marcha" : inicio + ", parado";
    }

    public override string DescribirObjetivo(EntradaRespaldo actual) => "deshabilitado, parado";

    public override void Aplicar(EntradaRespaldo actual)
    {
        Plataforma.Servicios.CambiarInicio(_servicio, TipoInicio.Deshabilitado, retrasado: false);
        Plataforma.Servicios.IntentarDetener(_servicio);
    }

    public override void Restaurar(EntradaRespaldo original)
    {
        if (original.InicioServicio is not (TipoInicio.Automatico or TipoInicio.Manual or TipoInicio.Deshabilitado))
            throw new InvalidDataException("el respaldo de este servicio está incompleto");
        Plataforma.Servicios.CambiarInicio(_servicio, original.InicioServicio.Value, original.InicioRetrasado == true);
        if (original.EstabaEnMarcha == true) Plataforma.Servicios.IntentarArrancar(_servicio);
    }

    public override bool EstaRestaurado(EntradaRespaldo actual, EntradaRespaldo original) =>
        actual.InicioServicio == original.InicioServicio
        && (original.InicioServicio != TipoInicio.Automatico
            || (actual.InicioRetrasado == true) == (original.InicioRetrasado == true));
}

/// <summary>Deshabilita una tarea programada.</summary>
internal sealed class CambioTarea : Cambio
{
    private readonly string _carpeta;
    private readonly string _nombre;

    public CambioTarea(string carpeta, string nombre)
        : base("Tarea", $@"tarea:{carpeta}\{nombre}", $@"Tarea {carpeta}\{nombre}")
    {
        _carpeta = carpeta;
        _nombre = nombre;
    }

    public override EntradaRespaldo Capturar()
    {
        EntradaRespaldo entrada = NuevaEntrada();
        entrada.TareaHabilitada = Plataforma.Tareas.EstaHabilitada(_carpeta, _nombre);
        entrada.Existia = entrada.TareaHabilitada is not null;
        return entrada;
    }

    public override bool ExisteAqui(EntradaRespaldo actual) => actual.Existia;

    public override bool DesaparecioDeWindows(EntradaRespaldo actual) => !actual.Existia;

    public override bool YaAplicado(EntradaRespaldo actual) => actual.TareaHabilitada == false;

    public override string Describir(EntradaRespaldo estado) =>
        estado.TareaHabilitada == true ? "habilitada" : "deshabilitada";

    public override string DescribirObjetivo(EntradaRespaldo actual) => "deshabilitada";

    public override void Aplicar(EntradaRespaldo actual) => Plataforma.Tareas.Habilitar(_carpeta, _nombre, habilitada: false);

    public override void Restaurar(EntradaRespaldo original) =>
        Plataforma.Tareas.Habilitar(_carpeta, _nombre, habilitada: original.TareaHabilitada == true);

    public override bool EstaRestaurado(EntradaRespaldo actual, EntradaRespaldo original) =>
        actual.TareaHabilitada == original.TareaHabilitada;
}

/// <summary>Cambia el plan de energía activo.</summary>
internal sealed class CambioPlanEnergia : Cambio
{
    private static readonly Guid AltoRendimiento = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    private static readonly Guid MaximoRendimiento = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

    /// <summary>Copia que crea este programa. Tiene siempre el mismo número para poder borrarla al revertir.</summary>
    private static readonly Guid PlanPropio = new("5f3d9c1e-7a42-4b86-9d15-c0e8a2b7f461");

    private readonly bool _maximo;

    /// <param name="maximo">true = Máximo rendimiento (equipos de mesa); false = Alto rendimiento.</param>
    public CambioPlanEnergia(bool maximo)
        : base("PlanEnergia", "energia:plan", "Plan de energía activo")
    {
        _maximo = maximo;
    }

    public override EntradaRespaldo Capturar()
    {
        EntradaRespaldo entrada = NuevaEntrada();
        entrada.Existia = true;
        entrada.Valor = Plataforma.Energia.PlanActivo().ToString("D");
        return entrada;
    }

    public override bool YaAplicado(EntradaRespaldo actual) =>
        Guid.TryParse(actual.Valor, out Guid plan)
        && (plan == AltoRendimiento || plan == MaximoRendimiento || plan == PlanPropio);

    public override string Describir(EntradaRespaldo estado) =>
        Guid.TryParse(estado.Valor, out Guid plan) ? Plataforma.Energia.Nombre(plan) : "desconocido";

    public override string DescribirObjetivo(EntradaRespaldo actual) =>
        _maximo ? "Máximo rendimiento" : "Alto rendimiento";

    public override void Aplicar(EntradaRespaldo actual)
    {
        if (!_maximo && Plataforma.Energia.Existe(AltoRendimiento)) Plataforma.Energia.Activar(AltoRendimiento);
        else if (CrearPlanPropio(_maximo ? MaximoRendimiento : AltoRendimiento)) Plataforma.Energia.Activar(PlanPropio);
        else Plataforma.Energia.Activar(AltoRendimiento); // Si tampoco existe, Windows da error y el cambio se anota como fallido.
    }

    public override void Restaurar(EntradaRespaldo original)
    {
        if (!Guid.TryParse(original.Valor, out Guid plan))
            throw new InvalidDataException("el respaldo del plan de energía está incompleto");
        Plataforma.Energia.Activar(plan);
        if (plan != PlanPropio && Plataforma.Energia.Existe(PlanPropio))
            Ejecutor.Sistema("powercfg.exe", "/delete", PlanPropio.ToString("D"));
    }

    /// <summary>Muchos equipos traen escondidos estos planes: se hace una copia visible a partir de la plantilla.</summary>
    private static bool CrearPlanPropio(Guid plantilla)
    {
        if (Plataforma.Energia.Existe(PlanPropio)) return true;
        ResultadoProceso resultado = Ejecutor.Sistema(
            "powercfg.exe", "/duplicatescheme", plantilla.ToString("D"), PlanPropio.ToString("D"));
        return resultado.Correcto && Plataforma.Energia.Existe(PlanPropio);
    }
}

/// <summary>Desactiva la compresión de memoria.</summary>
internal sealed class CambioCompresionMemoria : Cambio
{
    public CambioCompresionMemoria()
        : base("CompresionMemoria", "memoria:compresion", "Compresión de memoria (MMAgent)")
    {
    }

    public override bool SeVeAlReiniciar => true;

    public override EntradaRespaldo Capturar()
    {
        EntradaRespaldo entrada = NuevaEntrada();
        ResultadoProceso resultado = Ejecutor.PowerShell("(Get-MMAgent -ErrorAction Stop).MemoryCompression");
        string? respuesta = resultado.Lineas.LastOrDefault();
        if (resultado.Correcto && respuesta is "True" or "False")
        {
            entrada.Existia = true;
            entrada.Valor = respuesta;
        }
        return entrada;
    }

    /// <summary>Windows no informa de la compresión si el servicio SysMain está parado: en ese caso no se toca.</summary>
    public override bool ExisteAqui(EntradaRespaldo actual) => actual.Existia;

    public override bool YaAplicado(EntradaRespaldo actual) => actual.Valor == "False";

    public override string Describir(EntradaRespaldo estado) => estado.Valor == "True" ? "activada" : "desactivada";

    public override string DescribirObjetivo(EntradaRespaldo actual) =>
        "desactivada (Disable-MMAgent -MemoryCompression)";

    public override void Aplicar(EntradaRespaldo actual) => Cambiar("Disable-MMAgent");

    public override void Restaurar(EntradaRespaldo original) =>
        Cambiar(original.Valor == "True" ? "Enable-MMAgent" : "Disable-MMAgent");

    private static void Cambiar(string orden)
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(orden + " -MemoryCompression -ErrorAction Stop");
        if (!resultado.Correcto) throw new InvalidOperationException(resultado.Motivo);
    }
}
