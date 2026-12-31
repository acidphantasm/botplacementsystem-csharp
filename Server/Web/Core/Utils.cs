using BotPlacementSystemServer.Helpers;
using BotPlacementSystemServer.Web.Shared;

namespace BotPlacementSystemServer.Web.Core
{
    internal class Utils
    {
        private static void UpdatePendingState(bool changed, string caller)
        {
            if (changed)
            {
                MainLayout.PendingChanges.Add(caller);
            }
            else
            {
                MainLayout.PendingChanges.Remove(caller);
            }

            MainLayout.TriggerUIRefresh();
        }

        public static void UpdateView(bool holder, bool originalConfigValue, string caller)
        {
            UpdatePendingState(holder != originalConfigValue, caller);
        }

        public static void UpdateView(bool? holder, bool? originalConfigValue, string caller)
        {
            UpdatePendingState(holder != originalConfigValue, caller);
        }

        public static void UpdateView(int holder, int originalConfigValue, string caller)
        {
            UpdatePendingState(holder != originalConfigValue, caller);
        }

        public static void UpdateView(double holder, double originalConfigValue, string caller)
        {
            UpdatePendingState(!NumberHelper.Approximately(holder, originalConfigValue), caller);
        }

        public static void UpdateView(List<string> holder, List<string> originalConfigValue, string caller)
        {
            UpdatePendingState(!holder.SequenceEqual(originalConfigValue), caller);
        }

        public static void UpdateView(List<int> holder, List<int> originalConfigValue, string caller)
        {
            UpdatePendingState(!holder.SequenceEqual(originalConfigValue), caller);
        }

        public static void UpdateView(string holder, string originalConfigValue, string caller)
        {
            UpdatePendingState(holder != originalConfigValue, caller);
        }
    }
}
