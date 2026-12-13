using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// RimWorld 1.7 Harmony 补丁集合：
    /// 负责过场期间隐藏全部游戏 UI 与世界选中标记、锁定游戏暂停、接管镜头运动与拦截 ESC 键。
    /// </summary>
    internal static class HarmonyPatches
    {
        [HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
        public static class DrawActors
        {
            public static void Postfix(DynamicDrawManager __instance)
            {
                var stage = CutsceneManager.ActiveSession?.Stage;
                if (stage?.Map?.dynamicDrawManager != __instance) return;
                try { stage.Draw(); }
                catch (System.Exception e)
                {
                    Log.Error($"[CutsceneFramework] Actor rendering failed: {e}");
                    LongEventHandler.ExecuteWhenFinished(() =>
                    {
                        if (CutsceneManager.ActiveSession?.Stage == stage) CutsceneManager.Stop();
                    });
                }
            }
        }

        [HarmonyPatch(typeof(MusicManagerPlay), nameof(MusicManagerPlay.CurSanitizedVolume), MethodType.Getter)]
        public static class MuteGameMusic
        {
            public static void Postfix(ref float __result)
            {
                if (CutsceneManager.ActiveSession?.Music?.Override == true) __result = 0f;
            }
        }

        [HarmonyPatch(typeof(Game), nameof(Game.ExposeData))]
        public static class LeaveStageBeforeSaving
        {
            public static void Prefix()
            {
                if (Scribe.mode == LoadSaveMode.Saving && CutsceneManager.ActiveSession?.Stage != null)
                    CutsceneManager.Stop();
            }
        }

        // Waylith 先向已聚焦的窗口派发按键，再调用 UIRootOnGUI。
        [HarmonyPatch(typeof(GUI), nameof(GUI.DispatchInputToWindows))]
        public static class Patch_GUI_DispatchInputToWindows
        {
            public static bool Prefix()
            {
                return !CutsceneManager.TryHandleDialogueOverlayEsc();
            }
        }

        /// <summary>
        /// 电影式过场替换游戏 UI。仅对话模式先处理叠层输入，再在原版界面上绘制叠层。
        /// </summary>
        [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
        public static class Patch_UIRoot_Play_UIRootOnGUI
        {
            public static bool Prefix()
            {
                if (!CutsceneManager.IsCinematicPlaying)
                {
                    CutsceneManager.HandleDialogueOverlayInput();
                    return true;
                }

                UnityGUIBugsFixer.OnGUI();
                OriginalEventUtility.RecordOriginalEvent(Event.current);
                Text.StartOfOnGUI();

                try
                {
                    CutsceneManager.CutsceneOnGUI();
                }
                finally
                {
                    GUI.color = Color.white;
                    Text.Font = GameFont.Small;
                    Text.Anchor = TextAnchor.UpperLeft;
                    Text.WordWrap = true;
                    OriginalEventUtility.Reset();
                }

                return false;
            }

            public static void Postfix()
            {
                CutsceneManager.DrawDialogueOverlay();
            }
        }

        /// <summary>
        /// 2. 强制暂停游戏模拟（TickManager.ForcePaused = true）。
        /// </summary>
        [HarmonyPatch(typeof(TickManager), nameof(TickManager.ForcePaused), MethodType.Getter)]
        public static class Patch_TickManager_ForcePaused
        {
            public static void Postfix(ref bool __result)
            {
                if (!__result && CutsceneManager.IsCinematicPlaying && CutsceneManager.ActiveSession.PauseGame)
                {
                    __result = true;
                }
            }
        }

        /// <summary>
        /// 3. 声明过场期间玩家暂时移交控制权（自动屏蔽原版相机阻尼移动、下一名殖民者快捷键等）。
        /// </summary>
        [HarmonyPatch(typeof(Game), nameof(Game.PlayerHasControl), MethodType.Getter)]
        public static class Patch_Game_PlayerHasControl
        {
            public static void Postfix(ref bool __result)
            {
                if (__result && CutsceneManager.IsCinematicPlaying)
                {
                    __result = false;
                }
            }
        }

        /// <summary>
        /// 4. 跳过原版相机的滚轮/WASD/中键拖拽输入处理。
        /// </summary>
        [HarmonyPatch(typeof(CameraDriver), nameof(CameraDriver.CameraDriverOnGUI))]
        public static class Patch_CameraDriver_CameraDriverOnGUI
        {
            public static bool Prefix()
            {
                return !CutsceneManager.IsCinematicPlaying;
            }
        }

        // Camera+ 会把 RootSize 当作缩放输入再次映射。过场直接设置正交相机，
        // 因此地形区块和动态物体的裁剪必须使用最终投影尺寸及震屏后的位置。
        [HarmonyPatch(typeof(CameraDriver), nameof(CameraDriver.CurrentViewRect), MethodType.Getter)]
        public static class CinematicViewRect
        {
            public static bool Prefix(CameraDriver __instance, ref CellRect __result,
                ref int ___lastViewRectGetFrame, ref CellRect ___lastViewRect)
            {
                if (!CutsceneManager.IsCinematicPlaying || __instance != Find.CameraDriver)
                    return true;

                // CameraDriverBridge 在同帧切镜时将此缓存标为失效。
                if (___lastViewRectGetFrame != Time.frameCount)
                {
                    Camera camera = __instance.MyCamera;
                    if (camera == null || UI.screenHeight <= 0) return true;
                    Vector3 center = camera.transform.position;
                    float halfHeight = camera.orthographicSize;
                    float halfWidth = halfHeight * UI.screenWidth / UI.screenHeight;
                    ___lastViewRect = CellRect.FromLimits(
                        Mathf.FloorToInt(center.x - halfWidth - 1f),
                        Mathf.FloorToInt(center.z - halfHeight - 1f),
                        Mathf.CeilToInt(center.x + halfWidth),
                        Mathf.CeilToInt(center.z + halfHeight));
                    ___lastViewRectGetFrame = Time.frameCount;
                }
                __result = ___lastViewRect;
                return false;
            }
        }

        /// <summary>
        /// 5. 接管每帧相机更新，以真实帧时间（RealTime.realDeltaTime）平滑推进轨迹移动与放大缩小。
        /// </summary>
        [HarmonyPatch(typeof(CameraDriver), nameof(CameraDriver.Update))]
        public static class Patch_CameraDriver_Update
        {
            public static bool Prefix(CameraDriver __instance)
            {
                if (!CutsceneManager.IsCinematicPlaying)
                {
                    return true;
                }

                if (LongEventHandler.ShouldWaitForEvent)
                {
                    Current.SubcameraDriver?.UpdatePositions(__instance.MyCamera);
                    return false;
                }

                CutsceneManager.UpdateFromCameraDriver();
                return false;
            }
        }

        /// <summary>
        /// 6. 隐藏地图 3D 选中方框与范围圆圈叠加层。
        /// </summary>
        [HarmonyPatch(typeof(SelectionDrawer), nameof(SelectionDrawer.DrawSelectionOverlays))]
        public static class Patch_SelectionDrawer_DrawSelectionOverlays
        {
            public static bool Prefix()
            {
                return !CutsceneManager.IsCinematicPlaying;
            }
        }

        /// <summary>
        /// 7. 隐藏房间属性高亮网格叠加层。
        /// </summary>
        [HarmonyPatch(typeof(EnvironmentStatsDrawer), nameof(EnvironmentStatsDrawer.DrawRoomOverlays))]
        public static class Patch_EnvironmentStatsDrawer_DrawRoomOverlays
        {
            public static bool Prefix()
            {
                return !CutsceneManager.IsCinematicPlaying;
            }
        }

        /// <summary>
        /// 8. 隐藏多选殖民者移动箭头线。
        /// </summary>
        [HarmonyPatch(typeof(MultiPawnGotoController), nameof(MultiPawnGotoController.Draw))]
        public static class Patch_MultiPawnGotoController_Draw
        {
            public static bool Prefix()
            {
                return !CutsceneManager.IsCinematicPlaying;
            }
        }

        /// <summary>
        /// 9. 隐藏 Gizmo 范围与地图 UI 更新叠加层。
        /// </summary>
        [HarmonyPatch(typeof(MapGizmoUtility), nameof(MapGizmoUtility.MapUIUpdate))]
        public static class Patch_MapGizmoUtility_MapUIUpdate
        {
            public static bool Prefix()
            {
                return !CutsceneManager.IsCinematicPlaying;
            }
        }

        /// <summary>
        /// 10. 隐藏地图上的开采/砍伐/搬运等规划指令图标，保持过场画面干净。
        /// </summary>
        [HarmonyPatch(typeof(DesignationManager), nameof(DesignationManager.DrawDesignations))]
        public static class Patch_DesignationManager_DrawDesignations
        {
            public static bool Prefix()
            {
                return !CutsceneManager.IsCinematicPlaying;
            }
        }

        /// <summary>
        /// 10. 可选隐藏睡眠 Zzz / 心情气泡等 Mote。
        /// </summary>
        [HarmonyPatch(typeof(UIRoot), nameof(UIRoot.HideMotes), MethodType.Getter)]
        public static class Patch_UIRoot_HideMotes
        {
            public static void Postfix(ref bool __result)
            {
                if (!__result && CutsceneManager.IsCinematicPlaying && CutsceneManager.ActiveSession.HideMotes)
                {
                    __result = true;
                }
            }
        }

        /// <summary>
        /// 11. 退出到主菜单时安全清理正在运行的过场动画。
        /// </summary>
        [HarmonyPatch(typeof(GenScene), nameof(GenScene.GoToMainMenu))]
        public static class Patch_GenScene_GoToMainMenu
        {
            public static void Prefix()
            {
                if (CutsceneManager.IsPlaying)
                {
                    CutsceneManager.Stop(CutsceneEndReason.StateInvalidated);
                }
            }
        }
    }
}
