using BarcodeScanning;
using Microsoft.Extensions.Logging;

namespace Caminco
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder.UseMauiApp<App>()
                .UseBarcodeScanning()
                .ConfigureMauiHandlers(handlers =>
                {
#if ANDROID
                    handlers.AddHandler<Controls.SdCamera, Controls.SdCameraHandler>();
#endif
                })
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("Prompt-Regular.ttf", "Prompt");
                    fonts.AddFont("Prompt-Medium.ttf", "PromptBold");
                    fonts.AddFont("MaterialIconsRound-Regular.otf", "Material");
                });

#if DEBUG
            builder.Logging.AddDebug();
#endif
            return builder.Build();
        }
    }
}
