using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 镜头轨迹求值器：
    /// 同时支持分段关键帧（Keyframes）与多段离心 Catmull-Rom 平滑样条曲线（CatmullRomSpline），
    /// 并原生支持黑屏期间瞬间切镜（断开样条切线无拉扯）或黑屏期间连续平滑运镜。
    /// </summary>
    public sealed class CameraTrackEvaluator
    {
        public const float ReferenceRootSize = CameraDriver.StartingSize; // 24f
        public const float MinAllowedRootSize = 2.5f;
        public const float MaxAllowedRootSize = 95f;

        private struct CompiledSegment
        {
            public float StartTime;
            public float EndTime;
            public float Duration;
            public CutsceneTargetSpec FromSpec;
            public CutsceneTargetSpec ToSpec;
            public float FromSize;
            public float ToSize;
            public CutsceneEasing Easing;
        }

        private struct CompiledWaypoint
        {
            public float Time;
            public CutsceneTargetSpec TargetSpec;
            public float Size;
            public CutsceneEasing Easing;
        }

        private readonly CameraTrajectoryMode mode;
        private readonly Vector3 initialCameraPos;
        private readonly float initialCameraSize;
        private readonly List<CompiledSegment> segments = new List<CompiledSegment>();
        private readonly List<List<CompiledWaypoint>> splineChains = new List<List<CompiledWaypoint>>();

        public float TrackEndTime { get; private set; }

        public CameraTrackEvaluator(
            CameraTrajectoryMode trajectoryMode,
            IList<CameraKeyframe> keyframes,
            Vector3 initialPos,
            float initialSize,
            IList<CutsceneBlackout> blackouts = null)
        {
            mode = trajectoryMode;
            initialCameraPos = new Vector3(initialPos.x, 0f, initialPos.z);
            initialCameraSize = ClampRootSize(initialSize);

            List<CameraKeyframe> merged = MergeWithBlackoutCameraMoves(keyframes, blackouts);
            if (merged.Count == 0)
            {
                TrackEndTime = 0f;
                return;
            }

            if (mode == CameraTrajectoryMode.CatmullRomSpline)
            {
                CompileSplineChains(merged);
            }
            else
            {
                CompileSegments(merged);
            }
        }

        public static float ClampRootSize(float size)
        {
            return Mathf.Clamp(size, MinAllowedRootSize, MaxAllowedRootSize);
        }

        public static float ResolveSize(float explicitSize, float explicitZoom, float fallbackSize)
        {
            if (explicitSize > 0f)
            {
                return ClampRootSize(explicitSize);
            }
            if (explicitZoom > 0.01f)
            {
                return ClampRootSize(ReferenceRootSize / explicitZoom);
            }
            return ClampRootSize(fallbackSize);
        }

        private static List<CameraKeyframe> MergeWithBlackoutCameraMoves(
            IList<CameraKeyframe> baseTrack,
            IList<CutsceneBlackout> blackouts)
        {
            var sortable = new List<(float StartTime, int Order, CameraKeyframe Keyframe)>();
            int order = 0;
            float runningTime = 0f;

            if (baseTrack != null)
            {
                for (int i = 0; i < baseTrack.Count; i++)
                {
                    CameraKeyframe kf = baseTrack[i];
                    if (kf == null)
                    {
                        continue;
                    }
                    float resolvedStart = kf.startTime >= 0f ? kf.startTime : runningTime;
                    float dur = Mathf.Max(0f, kf.duration);
                    runningTime = Mathf.Max(runningTime, resolvedStart + dur);

                    CameraKeyframe clone = new CameraKeyframe
                    {
                        startTime = resolvedStart,
                        duration = dur,
                        cut = kf.cut,
                        from = kf.from,
                        to = kf.to,
                        fromSize = kf.fromSize,
                        fromZoom = kf.fromZoom,
                        size = kf.size,
                        zoom = kf.zoom,
                        easing = kf.easing
                    };
                    sortable.Add((resolvedStart, order++, clone));
                }
            }

            if (blackouts != null)
            {
                for (int i = 0; i < blackouts.Count; i++)
                {
                    CutsceneBlackout bo = blackouts[i];
                    if (bo == null || !bo.HasInlineCameraChange)
                    {
                        continue;
                    }
                    CameraKeyframe inlineKf = bo.CreateInlineCameraKeyframe();
                    if (inlineKf != null)
                    {
                        sortable.Add((inlineKf.startTime, order++, inlineKf));
                    }
                }
            }

            sortable.Sort((a, b) =>
            {
                int cmp = a.StartTime.CompareTo(b.StartTime);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });

            var result = new List<CameraKeyframe>(sortable.Count);
            for (int i = 0; i < sortable.Count; i++)
            {
                result.Add(sortable[i].Keyframe);
            }
            return result;
        }

        private void CompileSegments(IList<CameraKeyframe> keyframes)
        {
            float runningTime = 0f;
            CutsceneTargetSpec runningTarget = CutsceneTargetSpec.FromCurrentCamera();
            float runningSize = initialCameraSize;

            for (int i = 0; i < keyframes.Count; i++)
            {
                CameraKeyframe kf = keyframes[i];
                if (kf == null)
                {
                    continue;
                }

                float start = kf.startTime >= 0f ? kf.startTime : runningTime;
                float dur = Mathf.Max(0f, kf.duration);
                float end = start + dur;

                CutsceneTargetSpec fromSpec = kf.from ?? runningTarget;
                CutsceneTargetSpec toSpec = kf.to ?? fromSpec;

                float fromSize = ResolveSize(kf.fromSize, kf.fromZoom, runningSize);
                float toSize = ResolveSize(kf.size, kf.zoom, fromSize);

                segments.Add(new CompiledSegment
                {
                    StartTime = start,
                    EndTime = end,
                    Duration = dur,
                    FromSpec = fromSpec,
                    ToSpec = toSpec,
                    FromSize = fromSize,
                    ToSize = toSize,
                    Easing = kf.easing
                });

                if (end > runningTime)
                {
                    runningTime = end;
                }
                runningTarget = toSpec;
                runningSize = toSize;
            }

            TrackEndTime = runningTime;
        }

        private void CompileSplineChains(IList<CameraKeyframe> keyframes)
        {
            float runningTime = 0f;
            CutsceneTargetSpec runningTarget = CutsceneTargetSpec.FromCurrentCamera();
            float runningSize = initialCameraSize;

            List<CompiledWaypoint> currentChain = new List<CompiledWaypoint>();
            splineChains.Add(currentChain);

            CameraKeyframe first = keyframes[0];
            bool firstIsHardCutAtZero = first != null && (first.cut || (first.startTime <= 0.0001f && first.duration <= 0.0001f));
            if (first != null && first.from == null && !firstIsHardCutAtZero)
            {
                currentChain.Add(new CompiledWaypoint
                {
                    Time = 0f,
                    TargetSpec = CutsceneTargetSpec.FromCurrentCamera(),
                    Size = initialCameraSize,
                    Easing = CutsceneEasing.Linear
                });
            }

            for (int i = 0; i < keyframes.Count; i++)
            {
                CameraKeyframe kf = keyframes[i];
                if (kf == null)
                {
                    continue;
                }

                float start = kf.startTime >= 0f ? kf.startTime : runningTime;
                float dur = Mathf.Max(0f, kf.duration);
                float arrival = start + dur;

                bool startsNewChain = i > 0 && (kf.cut || dur <= 0.0001f || kf.from != null);
                if (startsNewChain && currentChain.Count > 0)
                {
                    currentChain = new List<CompiledWaypoint>();
                    splineChains.Add(currentChain);
                }

                if (kf.from != null)
                {
                    float originSize = ResolveSize(kf.fromSize, kf.fromZoom, runningSize);
                    currentChain.Add(new CompiledWaypoint
                    {
                        Time = start,
                        TargetSpec = kf.from,
                        Size = originSize,
                        Easing = CutsceneEasing.Linear
                    });
                    runningTarget = kf.from;
                    runningSize = originSize;
                }
                else if (startsNewChain && dur > 0.0001f && !kf.cut)
                {
                    currentChain.Add(new CompiledWaypoint
                    {
                        Time = start,
                        TargetSpec = runningTarget,
                        Size = runningSize,
                        Easing = CutsceneEasing.Linear
                    });
                }

                CutsceneTargetSpec target = kf.to ?? runningTarget;
                float size = ResolveSize(kf.size, kf.zoom, runningSize);

                currentChain.Add(new CompiledWaypoint
                {
                    Time = arrival,
                    TargetSpec = target,
                    Size = size,
                    Easing = kf.easing
                });

                if (arrival > runningTime)
                {
                    runningTime = arrival;
                }
                runningTarget = target;
                runningSize = size;
            }

            splineChains.RemoveAll(c => c.Count == 0);
            TrackEndTime = runningTime;
        }

        public void Evaluate(float time, Map map, CutsceneContext context, out Vector3 outPos, out float outSize)
        {
            if (mode == CameraTrajectoryMode.CatmullRomSpline)
            {
                EvaluateSplineChains(time, map, context, out outPos, out outSize);
                return;
            }
            EvaluateSegments(time, map, context, out outPos, out outSize);
        }

        private void EvaluateSegments(float time, Map map, CutsceneContext context, out Vector3 outPos, out float outSize)
        {
            if (segments.Count == 0)
            {
                outPos = initialCameraPos;
                outSize = initialCameraSize;
                return;
            }

            outPos = initialCameraPos;
            outSize = initialCameraSize;

            for (int i = 0; i < segments.Count; i++)
            {
                CompiledSegment seg = segments[i];
                if (time < seg.StartTime)
                {
                    break;
                }

                Vector3 toPos = seg.ToSpec.Resolve(map, context, initialCameraPos);
                if (seg.Duration <= 0.0001f || time >= seg.EndTime)
                {
                    outPos = toPos;
                    outSize = seg.ToSize;
                    continue;
                }

                Vector3 fromPos = seg.FromSpec.Resolve(map, context, initialCameraPos);
                float rawT = (time - seg.StartTime) / seg.Duration;
                float easedT = CutsceneEasingUtility.Evaluate(seg.Easing, rawT);
                outPos = Vector3.LerpUnclamped(fromPos, toPos, easedT);
                outSize = ClampRootSize(Mathf.LerpUnclamped(seg.FromSize, seg.ToSize, easedT));
                return;
            }
        }

        private void EvaluateSplineChains(float time, Map map, CutsceneContext context, out Vector3 outPos, out float outSize)
        {
            if (splineChains.Count == 0)
            {
                outPos = initialCameraPos;
                outSize = initialCameraSize;
                return;
            }

            List<CompiledWaypoint> activeChain = splineChains[0];
            for (int c = 0; c < splineChains.Count; c++)
            {
                List<CompiledWaypoint> chain = splineChains[c];
                if (time >= chain[0].Time)
                {
                    activeChain = chain;
                }
                else
                {
                    break;
                }
            }

            EvaluateSingleSplineChain(activeChain, time, map, context, out outPos, out outSize);
        }

        private void EvaluateSingleSplineChain(
            List<CompiledWaypoint> chain,
            float time,
            Map map,
            CutsceneContext context,
            out Vector3 outPos,
            out float outSize)
        {
            int count = chain.Count;
            if (count == 0)
            {
                outPos = initialCameraPos;
                outSize = initialCameraSize;
                return;
            }
            if (count == 1 || time <= chain[0].Time)
            {
                outPos = chain[0].TargetSpec.Resolve(map, context, initialCameraPos);
                outSize = chain[0].Size;
                return;
            }
            if (time >= chain[count - 1].Time)
            {
                outPos = chain[count - 1].TargetSpec.Resolve(map, context, initialCameraPos);
                outSize = chain[count - 1].Size;
                return;
            }

            int segIdx = count - 2;
            for (int i = 0; i < count - 1; i++)
            {
                if (time >= chain[i].Time && time <= chain[i + 1].Time)
                {
                    segIdx = i;
                    break;
                }
            }

            CompiledWaypoint w1 = chain[segIdx];
            CompiledWaypoint w2 = chain[segIdx + 1];
            float span = w2.Time - w1.Time;
            if (span <= 0.0001f)
            {
                outPos = w2.TargetSpec.Resolve(map, context, initialCameraPos);
                outSize = w2.Size;
                return;
            }

            float localU = CutsceneEasingUtility.Evaluate(w2.Easing, (time - w1.Time) / span);

            Vector3 p1 = w1.TargetSpec.Resolve(map, context, initialCameraPos);
            Vector3 p2 = w2.TargetSpec.Resolve(map, context, initialCameraPos);
            Vector3 p0 = segIdx > 0
                ? chain[segIdx - 1].TargetSpec.Resolve(map, context, initialCameraPos)
                : p1 + (p1 - p2);
            Vector3 p3 = segIdx + 2 < count
                ? chain[segIdx + 2].TargetSpec.Resolve(map, context, initialCameraPos)
                : p2 + (p2 - p1);

            outPos = EvaluateCentripetalCatmullRom(p0, p1, p2, p3, localU);
            if (map != null)
            {
                outPos.x = Mathf.Clamp(outPos.x, 1f, Mathf.Max(1f, map.Size.x - 1f));
                outPos.z = Mathf.Clamp(outPos.z, 1f, Mathf.Max(1f, map.Size.z - 1f));
            }
            outSize = ClampRootSize(Mathf.LerpUnclamped(w1.Size, w2.Size, localU));
        }

        /// <summary>
        /// 离心 Catmull-Rom 样条插值（alpha = 0.5），严格消除尖点与自相交过冲环。
        /// </summary>
        public static Vector3 EvaluateCentripetalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            u = Mathf.Clamp01(u);
            if ((p2 - p1).sqrMagnitude < 0.00001f)
            {
                return p2;
            }

            const float alpha = 0.5f;
            float t0 = 0f;
            float t1 = t0 + GetKnotInterval(p0, p1, alpha);
            float t2 = t1 + GetKnotInterval(p1, p2, alpha);
            float t3 = t2 + GetKnotInterval(p2, p3, alpha);

            float t = Mathf.Lerp(t1, t2, u);

            Vector3 a1 = SafeLerp(p0, p1, t0, t1, t);
            Vector3 a2 = SafeLerp(p1, p2, t1, t2, t);
            Vector3 a3 = SafeLerp(p2, p3, t2, t3, t);

            Vector3 b1 = SafeLerp(a1, a2, t0, t2, t);
            Vector3 b2 = SafeLerp(a2, a3, t1, t3, t);

            Vector3 c = SafeLerp(b1, b2, t1, t2, t);
            c.y = 0f;
            return c;
        }

        private static float GetKnotInterval(Vector3 a, Vector3 b, float alpha)
        {
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float distSq = dx * dx + dz * dz;
            if (distSq < 0.0001f)
            {
                return 0.01f;
            }
            return Mathf.Pow(distSq, 0.5f * alpha);
        }

        private static Vector3 SafeLerp(Vector3 a, Vector3 b, float ta, float tb, float t)
        {
            float denom = tb - ta;
            if (Mathf.Abs(denom) < 0.00001f)
            {
                return b;
            }
            float factor = (t - ta) / denom;
            return new Vector3(
                a.x + (b.x - a.x) * factor,
                0f,
                a.z + (b.z - a.z) * factor);
        }
    }
}
