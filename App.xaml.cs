using System.Windows;
using Bawami.Engine;

namespace Bawami;
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        try{
            var settings=AppSettings.Load();
            var args=Rev134Arguments.Parse(e.Args,settings);
            if(args.Destination!=null){
                var song=MidiSong.Load(args.FileName!);
                var synth=new Synth{Options=settings.Engine,Gain=settings.Gain};
                args.Apply(synth);
                await AudioExport.Render(song,synth,args.Destination,args.Quality,null,CancellationToken.None);
                if(!args.NoSave)settings.Save();
                Shutdown(0);
                return;
            }
            var window=new MainWindow(settings,args);
            MainWindow=window;
            ShutdownMode=ShutdownMode.OnMainWindowClose;
            window.Show();
        }catch(Exception error){
            if(e.Args.Any(a=>a.Equals("/writewavonly",StringComparison.OrdinalIgnoreCase)||a.Equals("/writeoggonly",StringComparison.OrdinalIgnoreCase)))
                Console.Error.WriteLine(error.Message);
            else MessageBox.Show(error.Message,"BaWaMI",MessageBoxButton.OK,MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
