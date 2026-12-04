namespace Spawntrap.Enums
{
    public enum BootstrapperStyle
    {
        VistaDialog,
        LegacyDialog2008,
        LegacyDialog2011,
        ProgressDialog,
        ClassicFluentDialog,
        ByfronDialog,
        [EnumName(StaticName = "Fluent")]
        FluentDialog,
        FluentAeroDialog,
        CustomDialog,
        [EnumName(StaticName = "Spawntrap")]
        SpawntrapDialog
    }
}
