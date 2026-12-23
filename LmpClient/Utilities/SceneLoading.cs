using UnityEngine;
using UnityEngine.SceneManagement;

namespace LmpClient.Utilities
{
    public static class SceneLoading
    {
        /// <summary>
        /// KSP saves the game when it leaves a scene, and the next scene begins with that save some seconds later. What changes in the
        /// game between them is lost. KSP waits a few frames in the new scene before it reads the save.
        /// </summary>
        public static bool IsRunning => (int)HighLogic.LoadedScene != SceneManager.GetActiveScene().buildIndex || Time.timeSinceLevelLoad < 1;
    }
}
