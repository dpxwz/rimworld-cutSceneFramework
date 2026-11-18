using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 描述过场动画中的一个空间目标位置（可用于镜头关键帧或世界投影字幕/对话框）。
    /// 支持在 XML 中直接填写 targetKey / cell / normalizedPos / worldPos，无需繁琐指定 mode。
    /// </summary>
    public class CutsceneTargetSpec
    {
        public CutsceneTargetMode mode = CutsceneTargetMode.Auto;

        /// <summary>在 CutsceneContext 中注册的目标键名（如 "hero"、"boss"、"altar"）。</summary>
        public string targetKey;

        /// <summary>地图格坐标，例如 (125, 0, 125)。</summary>
        public IntVec3 cell = IntVec3.Invalid;

        /// <summary>地图归一化比例坐标 (0..1, 0..1)，例如 (0.5, 0.5) 代表当前地图正中心。</summary>
        public Vector2 normalizedPos = new Vector2(-1f, -1f);

        /// <summary>精确世界坐标 Vector3。</summary>
        public Vector3 worldPos = new Vector3(float.NaN, 0f, float.NaN);

        /// <summary>在解析出的目标位置基础上叠加的世界坐标偏移量（例如 (0, 0, 1.5) 微调构图）。</summary>
        public Vector3 offset = Vector3.zero;

        public CutsceneTargetSpec()
        {
        }

        public static CutsceneTargetSpec FromCurrentCamera(Vector3 offset = default)
        {
            return new CutsceneTargetSpec
            {
                mode = CutsceneTargetMode.CurrentCamera,
                offset = offset
            };
        }

        public static CutsceneTargetSpec FromCell(IntVec3 cell, Vector3 offset = default)
        {
            return new CutsceneTargetSpec
            {
                mode = CutsceneTargetMode.MapCell,
                cell = cell,
                offset = offset
            };
        }

        public static CutsceneTargetSpec FromNormalizedMap(float nx, float nz, Vector3 offset = default)
        {
            return new CutsceneTargetSpec
            {
                mode = CutsceneTargetMode.NormalizedMapPos,
                normalizedPos = new Vector2(nx, nz),
                offset = offset
            };
        }

        public static CutsceneTargetSpec FromKey(string targetKey, Vector3 offset = default)
        {
            return new CutsceneTargetSpec
            {
                mode = CutsceneTargetMode.TargetKey,
                targetKey = targetKey,
                offset = offset
            };
        }

        public static CutsceneTargetSpec FromWorldPos(Vector3 pos, Vector3 offset = default)
        {
            return new CutsceneTargetSpec
            {
                mode = CutsceneTargetMode.WorldPos,
                worldPos = pos,
                offset = offset
            };
        }

        public CutsceneTargetMode EffectiveMode
        {
            get
            {
                if (mode != CutsceneTargetMode.Auto)
                {
                    return mode;
                }
                if (!string.IsNullOrEmpty(targetKey))
                {
                    return CutsceneTargetMode.TargetKey;
                }
                if (cell.IsValid)
                {
                    return CutsceneTargetMode.MapCell;
                }
                if (!float.IsNaN(worldPos.x) && !float.IsNaN(worldPos.z))
                {
                    return CutsceneTargetMode.WorldPos;
                }
                if (normalizedPos.x >= 0f && normalizedPos.y >= 0f)
                {
                    return CutsceneTargetMode.NormalizedMapPos;
                }
                return CutsceneTargetMode.CurrentCamera;
            }
        }

        public Vector3 Resolve(Map map, CutsceneContext context, Vector3 fallbackCameraPos)
        {
            Vector3 basePos = fallbackCameraPos;
            switch (EffectiveMode)
            {
                case CutsceneTargetMode.CurrentCamera:
                    basePos = fallbackCameraPos;
                    break;

                case CutsceneTargetMode.TargetKey:
                    if (context == null || !context.TryResolveTargetPosition(targetKey, out basePos))
                    {
                        basePos = MapCenterOrFallback(map, fallbackCameraPos);
                    }
                    break;

                case CutsceneTargetMode.MapCell:
                    basePos = cell.IsValid ? cell.ToVector3Shifted() : fallbackCameraPos;
                    break;

                case CutsceneTargetMode.NormalizedMapPos:
                    if (map != null)
                    {
                        float nx = Mathf.Clamp01(normalizedPos.x < 0f ? 0.5f : normalizedPos.x);
                        float nz = Mathf.Clamp01(normalizedPos.y < 0f ? 0.5f : normalizedPos.y);
                        basePos = new Vector3(
                            Mathf.Lerp(2f, map.Size.x - 2f, nx),
                            0f,
                            Mathf.Lerp(2f, map.Size.z - 2f, nz));
                    }
                    break;

                case CutsceneTargetMode.WorldPos:
                    if (!float.IsNaN(worldPos.x) && !float.IsNaN(worldPos.z))
                    {
                        basePos = worldPos;
                    }
                    break;
            }

            Vector3 resolved = new Vector3(basePos.x + offset.x, 0f, basePos.z + offset.z);
            if (map != null)
            {
                resolved.x = Mathf.Clamp(resolved.x, 1f, Mathf.Max(1f, map.Size.x - 1f));
                resolved.z = Mathf.Clamp(resolved.z, 1f, Mathf.Max(1f, map.Size.z - 1f));
            }
            return resolved;
        }

        private static Vector3 MapCenterOrFallback(Map map, Vector3 fallback)
        {
            return map != null ? map.Center.ToVector3Shifted() : fallback;
        }
    }
}
