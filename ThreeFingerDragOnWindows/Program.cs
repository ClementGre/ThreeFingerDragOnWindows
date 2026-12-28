using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;
using ThreeFingerDragOnWindows.utils;
using Application = Microsoft.UI.Xaml.Application;
using Utils = ThreeFingerDragOnWindows.utils.Utils;

namespace ThreeFingerDragOnWindows;

public class Program {
    // Must not be async or return a Task: [STAThread] would be silently ignored, and the UI thread needs to be STA.
    // Otherwise, the clipboard fails, and WinUI crashes (0xC000027B) when another program inspects the settings window
    // through UI Automation. See https://github.com/microsoft/microsoft-ui-xaml/issues/11139
    [STAThread]
    static int Main(string[] args){
        WinRT.ComWrappersSupport.InitializeComWrappers();

        (AppInstance existingInstance, bool existingInstanceIsAdmin) = FindExistingInstance();

        if(existingInstance != null){
            if(Utils.IsAppRunningAsAdministrator() && !existingInstanceIsAdmin && TerminateOldInstance(existingInstance.ProcessId)){
                Logger.Log("Unelevated instance found and killed. Starting the app");
                StartApp();
            } else{
                Logger.Log("Instance found, redirecting activation.");
                // Waited from another thread, so that the STA thread cannot deadlock on its own continuation.
                Task.Run(() => RedirectActivationAsync(existingInstance)).Wait();
                Logger.Log("Activation redirected.");
            }
        } else{
            Logger.Log("No instance found, starting the app.");
            StartApp();
        }
        return 0;
    }

    private static async Task RedirectActivationAsync(AppInstance instance){
        AppActivationArguments args = AppInstance.GetCurrent().GetActivatedEventArgs();
        await instance.RedirectActivationToAsync(args);
    }

    private static void StartApp(){
        AppInstance.FindOrRegisterForKey("ThreeFingerDragOnWindows-SingleInstance-" + (Utils.IsAppRunningAsAdministrator() ? "Admin" : "User"));
        AppInstance.GetCurrent().Activated += OnActivated;

        Application.Start((p) => {
            var context = new DispatcherQueueSynchronizationContext(
                DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }

    private static (AppInstance, bool) FindExistingInstance(){
        foreach(AppInstance appInstance in AppInstance.GetInstances()){
            if(appInstance.IsCurrent) continue;
            if(appInstance.Key.Equals("ThreeFingerDragOnWindows-SingleInstance-User")){
                return (appInstance, false);
            }

            if(appInstance.Key.Equals("ThreeFingerDragOnWindows-SingleInstance-Admin")){
                return (appInstance, true);
            }
        }

        return (null, false);
    }

    private static void OnActivated(object sender, AppActivationArguments args){
        (Application.Current as App)?.DispatcherQueue.TryEnqueue(() => { (Application.Current as App)?.OpenSettingsWindow(); });
    }

    private static bool TerminateOldInstance(uint processId){
        try{
            Process oldInstance = Process.GetProcessById((int) processId);
            oldInstance.Kill();
        } catch(Exception ex){
            Logger.Error(ex.ToString());
            return false;
        }

        return true;
    }
}
