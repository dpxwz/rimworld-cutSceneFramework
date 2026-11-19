using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 绑定在 Game 上的安全生命周期守护组件：
    /// 确保新开档、读档或离开游戏时不会残留任何过场动画锁定状态。
    /// </summary>
    public sealed class GameComponent_Cutscene : GameComponent
    {
        public GameComponent_Cutscene(Game game)
        {
        }

        public override void GameComponentUpdate()
        {
            CutsceneManager.UpdateDialogueOverlay();
        }

        public override void StartedNewGame()
        {
            base.StartedNewGame();
            if (CutsceneManager.IsPlaying)
            {
                CutsceneManager.Stop(CutsceneEndReason.StateInvalidated);
            }
        }

        public override void LoadedGame()
        {
            base.LoadedGame();
            if (CutsceneManager.IsPlaying)
            {
                CutsceneManager.Stop(CutsceneEndReason.StateInvalidated);
            }
        }
    }
}
