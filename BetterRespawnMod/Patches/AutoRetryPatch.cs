using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using static ChallengeScoreboard;

namespace BetterRespawnMod.Patches
{
    [HarmonyPatch(typeof(ChallengeScoreboard))]
    internal class AutoRetryPatch
    {

        public enum AutoRetryMode
        {
            Always,             // Always auto-retry 
            OnlyOnNoRecord,     // Auto-retry only if no new record was triggered. only works when having a connection
            OnlyOnFailure       // Auto-retry only if run was unsuccessful.
        }

        private static ConfigEntry<bool> EnableChallengeAutoRetry;
        private static ConfigEntry<AutoRetryMode> Mode;

        private static readonly AccessTools.FieldRef<ChallengeScoreboard, List<PickCursor>>
            cursorsRef = AccessTools.FieldRefAccess<ChallengeScoreboard, List<PickCursor>>("cursors");

        private static bool skip;

        public static void InitializeConfig(ConfigFile config)
        {
            EnableChallengeAutoRetry = config.Bind(
                "AutoRetry",
                "Enable",
                true,
                "Enables Auto-Retry in Challenge Mode."
            );

            Mode = config.Bind(
                "AutoRetry",
                "Mode",
                AutoRetryMode.OnlyOnNoRecord,
                "Controls when Challenge Mode auto-retry is triggered:\n" +
                "Always = always auto-retry\n" +
                "OnlyOnNoRecord = auto-retry only if no new record was set. Only works properly when having a connection.\n" +
                "OnlyOnFailure = auto-retry only on failed runs."
            );
        }

        [HarmonyPostfix]
        [HarmonyPatch("PopulateScoreboard")]
        private static void PopulateScoreboard_Postfix(
            List<ChallengeTimeData> noCoinsList,
            List<ChallengeTimeData> allCoinsList,
            LeaderboardMetadata metadata,
            ChallengeScoreboard __instance) 
        {
            if (!EnableChallengeAutoRetry.Value) 
                return;

            if (metadata != null)
            {
                bool shouldAutoRetry = false;

                switch (Mode.Value)
                {
                    case AutoRetryMode.OnlyOnNoRecord:
                        bool record = (metadata.newPersonalBestAllCoins ||
                                metadata.newPersonalBestNoCoins ||
                                metadata.newWorldRecordAllCoins ||
                                metadata.newWorldRecordNoCoins);
                        shouldAutoRetry = !record;
                        break;
                }
                // only set to true if we want to skip. dont overwride state if false.
                if (shouldAutoRetry)
                    skip = shouldAutoRetry;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("showResult")]
        private static IEnumerator ShowResult_Postfix(IEnumerator __result, ChallengeScoreboard __instance)
        {
            skip = false; //  only if connected the  PopulateScoreboard_Postfix will be called.

            // Check if run was successful
            bool success = (bool)AccessTools.Method(typeof(ChallengeScoreboard), "RunWasSuccessful")
                .Invoke(__instance, null);

            switch (Mode.Value)
            {
                case AutoRetryMode.Always:
                    skip = true;
                    break;

                case AutoRetryMode.OnlyOnFailure:
                    skip = !success;
                    break;

                case AutoRetryMode.OnlyOnNoRecord:
                    // Use skip value set by PopulateScoreboard
                    if (!success)
                        skip = true;
                    else
                        skip = false; // will be skipped later if no record
                    break;
            }

            if (!EnableChallengeAutoRetry.Value)
                skip = false;

            // Run original coroutine to completion
            while (__result.MoveNext())
            {
                if (skip)
                {
                    // Internal 'skip' flag overridde to skip animation. Only when auto retry and enabled.
                    AccessTools.Field(typeof(ChallengeScoreboard), "skip").SetValue(__instance, true);
                }
                yield return __result.Current;
            }
            
            if (!skip)
            {
                yield break;
            }

            // Get cursors reference
            List<PickCursor> cursors = cursorsRef(__instance);

            // Find local cursor
            PickCursor localCursor = cursors.Find(c =>
                c.NetworklocalNumber == 1 || c.AssociatedGamePlayer?.isLocalPlayer == true
            );

            // Get retry button and click it
            RetryButton retry = __instance.mainButtonsContainer
                .transform.GetChild(0)
                .GetComponent<RetryButton>();
            retry.OnAccept(localCursor);
        }

    }
}
