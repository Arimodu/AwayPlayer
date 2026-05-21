using AwayPlayer.Installers;
using AwayPlayer.Utils;
using HarmonyLib;
using IPA;
using IPA.Config;
using IPA.Config.Stores;
using SiraUtil.Zenject;
using System;
using System.Reflection;
using IPALogger = IPA.Logging.Logger;

namespace AwayPlayer
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    [NoEnableDisable]
    public class Plugin
    {
        internal static IPALogger Logger { get; set; }
        internal static Harmony Harmony { get; private set; }
        internal static Assembly Assembly { get; } = Assembly.GetExecutingAssembly();
        // Edited by GPT-5 Codex Default 2026-05-20
        // Runtime UI version reads compiled assembly metadata.
        // AssemblyInfo now owns displayed plugin version.
        internal static Version Version { get; } = Assembly.GetName().Version;

        public static string VersionString => Version.Revision == 0 ? $"{Version.Major}.{Version.Minor}.{Version.Build}" : Version.ToString();

        [Init]
        public Plugin(IPALogger logger, Config config, Zenjector zenject)
        {
            Logger = logger;
            zenject.UseLogger(logger);
            zenject.UseMetadataBinder<Plugin>();
            zenject.UseHttpService(SiraUtil.Web.HttpServiceType.UnityWebRequests);

            zenject.Install<APAppInstaller>(Location.App, config.Generated<APConfig>());
            zenject.Install<APMenuInstaller>(Location.Menu);
        }

        [OnStart]
        public void OnStart()
        {
            //Harmony = new Harmony("Arimodu.AwayPlayer");
            //Harmony.PatchAll(Assembly); // Will patch on first focus / defocus cycle
        }

        //[OnExit]
        //public void OnExit() => Harmony.UnpatchAll();

        /* TODO:
         * - Handle
         * - Floating button
         * - Player settings editor
         * - Filter by FC
         * - Instant load option
         * - Set timeout time option
         * - Multifilter (right settings, middle filters, left single filter, bottom totals)
         * - In game controller
         * - Queue view
         * - Picks / Bans
         * - Small menu integration
         * 
        */
    }
}
