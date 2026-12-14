using System;
using UnityEngine;

namespace tmkoc.robotrescue
{
    public class GameManager : MonoBehaviour
    {
        [SerializeField] private LevelManager levelManager;
        [SerializeField] private SoundManager soundManager;
        [SerializeField] private RescueMissionController missionController;
        [SerializeField] private RobotCharacter robot;
        private static GameManager instance;


        public static GameManager Instance { get { return instance; } }
        public LevelManager LevelManager { get { return levelManager; } }
        public SoundManager SoundManager { get { return soundManager; } }
        public RescueMissionController MissionController { get { return missionController; } }
        public RobotCharacter Robot { get { return robot; } }


        private void Awake()
        {
            if (instance == null)
            {
                instance = this;
                // The robot rig is saved switched off so its 2D skinning never runs in the editor. Running there, it
                // made asset bundle builds throw IndexOutOfRangeException (SkinDeformBatchedJob) while the build
                // unloaded the robot's sprites. It is switched on here, when the game starts.
                if (robot != null && robot.transform.parent != null) robot.transform.parent.gameObject.SetActive(true);
            }
            else
            {
                Destroy(gameObject);
            }
        }


        #region Events
        public event Action OnLevelWin;
        public event Action OnLevelLose;
        public event Action OnLevelStart;
        public event Action OnLevelReset;
        public void InvokeLevelReset() => OnLevelReset?.Invoke();
        public void InvokeLevelStart() => OnLevelStart?.Invoke();
        public void InvokeLevelWin() => OnLevelWin?.Invoke();
        public void InvokeLevelLose() => OnLevelLose?.Invoke();
        #endregion
    }
}
