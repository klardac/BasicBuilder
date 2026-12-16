using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace BasicBuilder.EditorTools
{
    /// <summary>A build starts with nothing waiting: an undo's roots still to look at are looked at first.</summary>
    sealed class SettleBeforeBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report) => BuilderSystem.Settle();
    }
}
