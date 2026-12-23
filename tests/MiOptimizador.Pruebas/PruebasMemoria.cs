using System.Runtime.InteropServices;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// El limpiador de memoria, con unas listas de mentira: estas pruebas nunca vacían la memoria del equipo donde se pasan.
/// Solo una, en GitHub, lee la memoria de verdad, y leer no cambia nada. La que la vacía de verdad, y solo con la orden
/// suave, está en PruebasEnMaquinaReal.cs.
/// </summary>
public sealed class PruebasMemoria : PruebaSimulada, IDisposable
{
    private const long Mega = 1024 * 1024;

    private readonly IListasDeMemoria _deVerdad = LimpiadorMemoria.Listas;
    private readonly ListasDeMentira _listas = new();

    public PruebasMemoria() => LimpiadorMemoria.Listas = _listas;

    /// <summary>Deja las listas de verdad para lo que venga después.</summary>
    public new void Dispose()
    {
        LimpiadorMemoria.Listas = _deVerdad;
        base.Dispose();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Cada_orden_se_manda_una_sola_vez_con_su_numero(int numero)
    {
        ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar((OrdenMemoria)numero);

        Assert.True(resultado.Hecho, resultado.Mensaje);
        Assert.Equal(numero, (int)Assert.Single(_listas.Ordenes));
        Assert.Equal((OrdenMemoria)numero, resultado.Orden);
        Assert.NotNull(resultado.Antes);
        Assert.NotNull(resultado.Despues);
        Assert.Empty(Windows.Sucesos); // No toca ningún ajuste de Windows.
    }

    [Theory]
    [InlineData(5, "En espera de baja prioridad: 1.200 MB → 0 MB (se han liberado 1.200 MB).")]
    [InlineData(4, "En espera: 3.210 MB → 410 MB (se han liberado 2.800 MB).")]
    [InlineData(3, "Modificada: 300 MB → 12 MB (se han guardado en el disco 288 MB; siguen en la memoria, ahora «en espera»).")]
    [InlineData(2, "En uso: 9.000 MB → 5.500 MB (los programas han soltado 3.500 MB y los recuperarán cuando los necesiten).")]
    public void El_mensaje_dice_cuanto_habia_antes_y_cuanto_queda(int numero, string esperado)
    {
        _listas.Lecturas.Enqueue(Estado(enUso: 9_000, modificada: 300, enEspera: 3_210, enEsperaBaja: 1_200));
        _listas.Lecturas.Enqueue(Estado(enUso: 5_500, modificada: 12, enEspera: 410, enEsperaBaja: 0));

        ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar((OrdenMemoria)numero);

        Assert.Equal(esperado, resultado.Mensaje);
    }

    [Fact]
    public void Si_no_baja_o_ya_estaba_vacia_no_se_inventa_nada()
    {
        _listas.Lecturas.Enqueue(Estado(enEspera: 410, enEsperaBaja: 0));
        _listas.Lecturas.Enqueue(Estado(enEspera: 415, enEsperaBaja: 0)); // Windows ya la está volviendo a llenar.
        ResultadoMemoria noBaja = LimpiadorMemoria.Ejecutar(OrdenMemoria.VaciarEnEspera);

        _listas.Lecturas.Enqueue(Estado(enEsperaBaja: 0));
        _listas.Lecturas.Enqueue(Estado(enEsperaBaja: 0));
        ResultadoMemoria vacia = LimpiadorMemoria.Ejecutar(OrdenMemoria.VaciarEnEsperaBaja);

        Assert.Equal("En espera: 410 MB → 415 MB (no ha bajado).", noBaja.Mensaje);
        Assert.Equal("En espera de baja prioridad: 0 MB → 0 MB (estaba vacía).", vacia.Mensaje);
    }

    [Fact]
    public void En_simulacion_no_se_vacia_nada()
    {
        Motor.Simulacion = true;

        ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar(OrdenMemoria.VaciarWorkingSets);

        Assert.False(resultado.Hecho);
        Assert.StartsWith("SIMULACIÓN:", resultado.Mensaje);
        Assert.Empty(_listas.Ordenes);
    }

    [Fact]
    public void Sin_el_privilegio_se_explica_que_hace_falta_ser_administrador()
    {
        // STATUS_PRIVILEGE_NOT_HELD: lo que contesta Windows cuando el privilegio no está encendido.
        _listas.FalloAlEjecutar = new ErrorDeMemoria("El cliente no dispone de un privilegio requerido",
            unchecked((int)0xC0000061));

        ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar(OrdenMemoria.VaciarEnEspera);

        Assert.False(resultado.Hecho);
        Assert.Contains("administrador", resultado.Mensaje);
        Assert.NotNull(resultado.Antes);
        Assert.Null(resultado.Despues);
    }

    [Fact]
    public void Ningun_fallo_cierra_el_programa()
    {
        _listas.FalloAlEjecutar = new ErrorDeMemoria("Acceso denegado (código 0xC0000022)", unchecked((int)0xC0000022));
        ResultadoMemoria deWindows = LimpiadorMemoria.Ejecutar(OrdenMemoria.VolcarModificada);

        _listas.FalloAlEjecutar = new InvalidOperationException("algo que nadie esperaba");
        ResultadoMemoria inesperado = LimpiadorMemoria.Ejecutar(OrdenMemoria.VolcarModificada);

        Assert.False(deWindows.Hecho);
        Assert.Contains("Acceso denegado", deWindows.Mensaje);
        Assert.False(inesperado.Hecho);
        Assert.Contains("algo que nadie esperaba", inesperado.Mensaje);
    }

    [Fact]
    public void Si_no_se_puede_medir_se_hace_igual_y_se_dice()
    {
        _listas.FalloAlLeer = new ErrorDeMemoria("Windows no lo ha dicho", 0);

        ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar(OrdenMemoria.VaciarEnEsperaBaja);

        Assert.True(resultado.Hecho);
        Assert.Equal(OrdenMemoria.VaciarEnEsperaBaja, Assert.Single(_listas.Ordenes));
        Assert.Contains("no se ha podido medir", resultado.Mensaje);
    }

    [Fact]
    public void Leer_solo_falla_con_ErrorDeMemoria()
    {
        _listas.FalloAlLeer = new InvalidOperationException("se ha roto");

        ErrorDeMemoria error = Assert.Throws<ErrorDeMemoria>(() => LimpiadorMemoria.Leer());

        Assert.Contains("se ha roto", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(6)]
    public void Las_ordenes_que_no_son_de_vaciar_no_se_mandan_nunca(int numero)
    {
        // El 0 y el 1 son órdenes de SysMain, y el 6 ya no es ninguna.
        ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar((OrdenMemoria)numero);

        Assert.False(resultado.Hecho);
        Assert.Empty(_listas.Ordenes);
    }

    [Fact]
    public void Solo_pide_confirmacion_vaciar_la_memoria_de_los_programas()
    {
        OrdenMemoria conPregunta = Assert.Single(Enum.GetValues<OrdenMemoria>(),
            orden => LimpiadorMemoria.PideConfirmacion(orden));

        Assert.Equal(OrdenMemoria.VaciarWorkingSets, conPregunta);
    }

    [Fact]
    public void Cada_orden_tiene_su_titulo_y_su_explicacion()
    {
        OrdenMemoria[] ordenes = Enum.GetValues<OrdenMemoria>();

        Assert.Equal(4, ordenes.Length);
        Assert.Equal(4, ordenes.Select(orden => LimpiadorMemoria.Titulo(orden)).Distinct().Count());
        Assert.All(ordenes, orden => Assert.False(string.IsNullOrWhiteSpace(LimpiadorMemoria.Explicacion(orden))));
        Assert.StartsWith("Suave", LimpiadorMemoria.Titulo(OrdenMemoria.VaciarEnEsperaBaja));
        Assert.Contains("caché", LimpiadorMemoria.Aviso);
    }

    [Fact]
    public void Mb_siempre_en_megas_con_punto_para_los_miles()
    {
        Assert.Equal("0 MB", LimpiadorMemoria.Mb(0));
        Assert.Equal("2 MB", LimpiadorMemoria.Mb(Mega + Mega / 2)); // 1,5 MB se redondea hacia arriba.
        Assert.Equal("1.234 MB", LimpiadorMemoria.Mb(1_234 * Mega));
        Assert.Equal("32.768 MB", LimpiadorMemoria.Mb(32_768 * Mega)); // Nunca en GB.
    }

    [Fact]
    public void El_reparto_se_calcula_con_las_paginas_de_cada_lista()
    {
        var listas = new NativoMemoria.SYSTEM_MEMORY_LIST_INFORMATION
        {
            ZeroPageCount = (nuint)100,
            FreePageCount = (nuint)50,
            ModifiedPageCount = (nuint)30,
            ModifiedNoWritePageCount = (nuint)2,
            PageCountByPriority = Paginas(10, 0, 0, 0, 0, 400, 20, 5),
            // Contadores desde que arrancó Windows: aunque sean enormes, no son memoria.
            RepurposedPagesByPriority = Paginas(9_000_000, 0, 0, 0, 0, 70_000_000, 0, 0),
            ModifiedPageCountPageFile = (nuint)25, // Ya está dentro de la modificada.
        };

        EstadoMemoria estado = ListasDeMemoriaDeWindows.Calcular(listas, total: 1_000 * 4096, pagina: 4096, comprimida: -1,
            DateTime.Now);
        EstadoMemoria imposible = ListasDeMemoriaDeWindows.Calcular(listas, total: 4096, pagina: 4096, comprimida: -1,
            DateTime.Now);

        Assert.Equal(150L * 4096, estado.Libre);
        Assert.Equal(32L * 4096, estado.Modificada);
        Assert.Equal(435L * 4096, estado.EnEspera);
        Assert.Equal(10L * 4096, estado.EnEsperaBaja);
        Assert.Equal(383L * 4096, estado.EnUso);
        Assert.Equal(-1L, estado.Comprimida);
        Assert.Equal(estado.Total, estado.EnUso + estado.Modificada + estado.EnEspera + estado.Libre);
        Assert.Equal(0L, imposible.EnUso); // Si las listas suman más que el total, «en uso» no baja de 0.
    }

    [Fact]
    public void Los_datos_para_Windows_tienen_la_forma_que_espera()
    {
        // Las pruebas se compilan para x64: ahí SYSTEM_MEMORY_LIST_INFORMATION son 22 números de 8 bytes.
        Assert.Equal(8, IntPtr.Size);
        Assert.Equal(176, Marshal.SizeOf<NativoMemoria.SYSTEM_MEMORY_LIST_INFORMATION>());
        Assert.Equal(16, Marshal.SizeOf<NativoMemoria.TOKEN_PRIVILEGES>());
        Assert.Equal(8, Marshal.SizeOf<NativoMemoria.LUID>());
        Assert.Equal(0x50, NativoMemoria.SystemMemoryListInformation);
        Assert.Equal(unchecked((int)0xC0000061), NativoMemoria.STATUS_PRIVILEGE_NOT_HELD);

        // Los números de SYSTEM_MEMORY_LIST_COMMAND.
        Assert.Equal(2, (int)OrdenMemoria.VaciarWorkingSets);
        Assert.Equal(3, (int)OrdenMemoria.VolcarModificada);
        Assert.Equal(4, (int)OrdenMemoria.VaciarEnEspera);
        Assert.Equal(5, (int)OrdenMemoria.VaciarEnEsperaBaja);
    }

    [SoloEnGitHub("lee la memoria de verdad")]
    public void Leer_la_memoria_de_verdad_da_cuentas_que_cuadran()
    {
        EstadoMemoria estado = new ListasDeMemoriaDeWindows().Leer();

        Assert.True(estado.Total > 0);
        Assert.True(estado.EnUso > 0);
        Assert.True(estado is { Modificada: >= 0, EnEspera: >= 0, Libre: >= 0, Comprimida: >= -1 });
        Assert.InRange(estado.EnEsperaBaja, 0, estado.EnEspera);
        Assert.Equal(estado.Total, estado.EnUso + estado.Modificada + estado.EnEspera + estado.Libre);
    }

    /// <summary>Un reparto de 16 GB con esos MB en cada lista. Lo que sobra queda libre.</summary>
    private static EstadoMemoria Estado(long enUso = 9_000, long modificada = 300, long enEspera = 3_210,
        long enEsperaBaja = 1_200) =>
        new(16_384 * Mega, enUso * Mega, modificada * Mega, enEspera * Mega, enEsperaBaja * Mega,
            (16_384 - enUso - modificada - enEspera) * Mega, -1, DateTime.Now);

    /// <summary>Números de páginas como los da Windows, del tamaño de un puntero.</summary>
    private static nuint[] Paginas(params ulong[] cuantas) => Array.ConvertAll(cuantas, cuanto => (nuint)cuanto);

    /// <summary>Unas listas de mentira: apuntan cada orden que les llega y contestan lo que se les diga.</summary>
    private sealed class ListasDeMentira : IListasDeMemoria
    {
        /// <summary>Lo que contestan al leer, por orden. Si se acaba, un reparto cualquiera.</summary>
        public Queue<EstadoMemoria> Lecturas { get; } = new();

        /// <summary>Las órdenes que han llegado a «Windows».</summary>
        public List<OrdenMemoria> Ordenes { get; } = [];

        public Exception? FalloAlLeer { get; set; }
        public Exception? FalloAlEjecutar { get; set; }

        public EstadoMemoria Leer()
        {
            if (FalloAlLeer is not null) throw FalloAlLeer;
            return Lecturas.Count > 0 ? Lecturas.Dequeue() : Estado();
        }

        public void Ejecutar(OrdenMemoria orden)
        {
            Ordenes.Add(orden);
            if (FalloAlEjecutar is not null) throw FalloAlEjecutar;
        }
    }
}
