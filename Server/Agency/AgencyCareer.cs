using Server.Settings.Structures;
using System;

namespace Server.Agency
{
    /// <summary>
    /// Changes the funds, science and reputation of an agency: stores the new total and tells it to all members. One change comes after the
    /// other, also when an admin sets a value while a player spends something.
    /// </summary>
    public static class AgencyCareer
    {
        /// <summary>KSP's reputation goes from the negative of this to this</summary>
        private const float HighestReputation = 1000;

        /// <param name="change">Gets the old total and answers the new one</param>
        public static void ChangeFunds(Agency agency, Func<double, double> change, string reason)
        {
            lock (agency.CareerLock)
            {
                var total = change(agency.Funds);
                AgencySystem.SetAgencyFunds(agency, total, reason);
                AgencyScenarioUpdater.WriteFunds(agency.Id, total);
                AgencyFanout.PushFundsToMembers(agency, total, reason);
            }
        }

        /// <param name="change">Gets the old total and answers the new one</param>
        public static void ChangeScience(Agency agency, Func<float, float> change, string reason)
        {
            lock (agency.CareerLock)
            {
                var total = change(agency.Science);
                AgencySystem.SetAgencyScience(agency, total, reason);
                AgencyScenarioUpdater.WriteScience(agency.Id, total);
                AgencyFanout.PushScienceToMembers(agency, total, reason);
            }
        }

        /// <param name="change">Gets the old total and answers the new one</param>
        public static void ChangeReputation(Agency agency, Func<float, float> change, string reason)
        {
            lock (agency.CareerLock)
            {
                var total = change(agency.Reputation);
                AgencySystem.SetAgencyReputation(agency, total, reason);
                AgencyScenarioUpdater.WriteReputation(agency.Id, total);
                AgencyFanout.PushReputationToMembers(agency, total, reason);
            }
        }

        public static double PossibleFunds(double funds) => GameplaySettings.SettingsStore.AllowNegativeCurrency ? funds : Math.Max(0, funds);

        public static float PossibleReputation(float reputation) => Math.Clamp(reputation, -HighestReputation, HighestReputation);
    }
}
