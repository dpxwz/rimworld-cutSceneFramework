using System;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// RimWorld 1.7 CameraDriver 底层桥接器：
    /// 在过场动画期间绕过原版输入阻尼与暂停震屏限制，实现帧率无关的丝滑镜头移动、黑屏期间瞬移/运镜、任意倍率缩放与暂停态震屏。
    /// </summary>
    public static class CameraDriverBridge
    {
        private static readonly AccessTools.FieldRef<CameraDriver, Vector3> RootPosRef;
        private static readonly AccessTools.FieldRef<CameraDriver, float> RootSizeRef;
        private static readonly AccessTools.FieldRef<CameraDriver, float> DesiredSizeRef;
        private static readonly AccessTools.FieldRef<CameraDriver, Vector3> VelocityRef;
        private static readonly AccessTools.FieldRef<CameraDriver, Vector2> DesiredDollyRef;
        private static readonly AccessTools.FieldRef<CameraDriver, Vector2> DesiredDollyRawRef;
        private static readonly AccessTools.FieldRef<CameraDriver, CameraPanner> PannerRef;
        private static readonly AccessTools.FieldRef<CameraDriver, GameObject> ReverbDummyRef;
        private static readonly AccessTools.FieldRef<int> LastViewRectGetFrameRef;
        private static readonly bool FastFieldRefsReady;

        static CameraDriverBridge()
        {
            try
            {
                RootPosRef = AccessTools.FieldRefAccess<CameraDriver, Vector3>("rootPos");
                RootSizeRef = AccessTools.FieldRefAccess<CameraDriver, float>("rootSize");
                DesiredSizeRef = AccessTools.FieldRefAccess<CameraDriver, float>("desiredSize");
                VelocityRef = AccessTools.FieldRefAccess<CameraDriver, Vector3>("velocity");
                DesiredDollyRef = AccessTools.FieldRefAccess<CameraDriver, Vector2>("desiredDolly");
                DesiredDollyRawRef = AccessTools.FieldRefAccess<CameraDriver, Vector2>("desiredDollyRaw");
                PannerRef = AccessTools.FieldRefAccess<CameraDriver, CameraPanner>("panner");
                ReverbDummyRef = AccessTools.FieldRefAccess<CameraDriver, GameObject>("reverbDummy");
                LastViewRectGetFrameRef = AccessTools.StaticFieldRefAccess<int>(AccessTools.Field(typeof(CameraDriver), "lastViewRectGetFrame"));
                FastFieldRefsReady = true;
            }
            catch (Exception ex)
            {
                FastFieldRefsReady = false;
                Log.Warning("[CutsceneFramework] CameraDriver fast field refs fallback to public API: " + ex.Message);
            }
        }

        public static Vector3 GetCurrentRootPos(CameraDriver driver)
        {
            if (driver == null)
            {
                return Vector3.zero;
            }
            if (FastFieldRefsReady)
            {
                return RootPosRef(driver);
            }
            return driver.MyCamera != null ? driver.MyCamera.transform.position : driver.MapPosition.ToVector3Shifted();
        }

        public static float GetCurrentRootSize(CameraDriver driver)
        {
            if (driver == null)
            {
                return CameraDriver.StartingSize;
            }
            return driver.ZoomRootSize;
        }

        /// <summary>
        /// 将过场镜头状态直接应用到 CameraDriver 与底层正交相机（支持黑屏期间瞬间切镜或连续移动，并即时刷新视锥裁剪缓存）。
        /// </summary>
        public static void ApplyCutsceneCamera(CameraDriver driver, Vector3 targetPos, float targetSize, Vector3 cutsceneShakeOffset)
        {
            if (driver == null)
            {
                return;
            }

            float clampedSize = CameraTrackEvaluator.ClampRootSize(targetSize);
            float minCfg = driver.config != null ? driver.config.sizeRange.min : 11f;
            float maxCfg = driver.config != null ? Mathf.Max(minCfg + 1f, driver.config.sizeRange.max) : 60f;
            float normalizedAlt = Mathf.Clamp01((clampedSize - minCfg) / (maxCfg - minCfg));
            float altitudeY = Mathf.Lerp(CameraDriver.MinAltitude, 65f, normalizedAlt);

            Vector3 finalRootPos = new Vector3(targetPos.x, altitudeY, targetPos.z);

            if (FastFieldRefsReady)
            {
                RootPosRef(driver) = finalRootPos;
                RootSizeRef(driver) = clampedSize;
                DesiredSizeRef(driver) = clampedSize;
                VelocityRef(driver) = Vector3.zero;
                DesiredDollyRef(driver) = Vector2.zero;
                DesiredDollyRawRef(driver) = Vector2.zero;

                ref CameraPanner panner = ref PannerRef(driver);
                panner.Moving = false;

                Camera cam = driver.MyCamera;
                if (cam != null)
                {
                    cam.orthographicSize = clampedSize;
                    cam.transform.position = finalRootPos + cutsceneShakeOffset;
                }

                GameObject reverb = ReverbDummyRef(driver);
                if (reverb != null)
                {
                    reverb.transform.position = new Vector3(finalRootPos.x, 65f, finalRootPos.z);
                }

                // 立即使同帧 CurrentViewRect 缓存失效，确保黑屏切镜后新位置的地图块与动态物体当帧即完成可见性刷新
                LastViewRectGetFrameRef() = -1;
            }
            else
            {
                driver.SetRootPosAndSize(finalRootPos, clampedSize);
            }

            Current.SubcameraDriver?.UpdatePositions(driver.MyCamera);

            if (Find.CurrentMap != null && Find.CurrentMap.rememberedCameraPos != null)
            {
                Find.CurrentMap.rememberedCameraPos.rootPos = finalRootPos;
                Find.CurrentMap.rememberedCameraPos.rootSize = clampedSize;
            }
        }
    }
}
