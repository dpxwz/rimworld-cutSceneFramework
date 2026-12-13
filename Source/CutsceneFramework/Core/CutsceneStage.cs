using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    public sealed class CutsceneMapDef : Def
    {
        public int width = 80, height = 80;
        public TerrainDef ground;
        public List<StageRect> layout = new();

        internal bool Contains(IntVec3 p) => p.y == 0 && p.x >= 0 && p.z >= 0 && p.x < width && p.z < height;

        internal void Validate()
        {
            if (width < 32 || height < 32 || width > 400 || height > 400 || ground == null)
                throw new ArgumentException("Stage needs ground and dimensions between 32 and 400.");
            var occupied = new HashSet<IntVec3>();
            foreach (var r in layout)
            {
                if (r == null || !Contains(r.cell) || r.width < 1 || r.height < 1 ||
                    r.width > width - r.cell.x || r.height > height - r.cell.z ||
                    (r.terrain == null && r.prop == null))
                    throw new ArgumentException("Invalid stage rectangle or missing terrain/prop.");
                if (r.prop != null && (r.prop.category != ThingCategory.Building ||
                    r.prop.MadeFromStuff != (r.stuff != null) || (r.stuff != null && r.stuff.stuffProps?.CanMake(r.prop) != true)))
                    throw new ArgumentException($"Invalid building or stuff at {r.cell}.");
                if (r.prop == null) continue;
                foreach (var p in r.Cells)
                foreach (var cell in GenAdj.OccupiedRect(p, r.rotation, r.prop.size))
                    if (!Contains(cell) || !occupied.Add(cell))
                        throw new ArgumentException($"Overlapping or out-of-bounds building at {p}.");
            }
        }

        internal void Build(Map map)
        {
            foreach (var p in map.AllCells)
                map.terrainGrid.SetTerrain(p, ground);
            foreach (var r in layout)
            foreach (var p in r.Cells)
            {
                if (r.terrain != null) map.terrainGrid.SetTerrain(p, r.terrain);
                if (r.prop == null) continue;
                GenSpawn.Spawn(ThingMaker.MakeThing(r.prop, r.stuff), p, map, r.rotation);
            }
            map.fogGrid.ClearAllFog();
        }
    }

    public sealed class StageRect
    {
        internal CellRect Cells => new(cell.x, cell.z, width, height);
        public IntVec3 cell = IntVec3.Invalid;
        public int width = 1, height = 1;
        public TerrainDef terrain;
        public ThingDef prop, stuff;
        public Rot4 rotation = Rot4.South;
    }

    public sealed class CutsceneActor
    {
        public string id, name;
        public PawnKindDef kind;
        public int seed;
        public Gender? gender;
        public IntVec3 cell = IntVec3.Invalid;
        public Rot4 rotation = Rot4.South;
        public ThingDef equipment, stuff;
        public bool drafted;
    }

    public enum ActorAction { MoveTo, Face, Draft, Undraft }

    public sealed class ActorCue
    {
        public float time, duration;
        public string actor;
        public ActorAction action;
        public IntVec3 destination = IntVec3.Invalid;
        public Rot4 rotation = Rot4.South;
    }

    internal sealed class CutsceneStage : IDisposable
    {
        private sealed class Performer
        {
            public Pawn pawn;
            public ThingWithComps equipment;
            public bool drafted;
            public Vector3 position, origin, destination;
            public float start, duration;
            private float accelerationTime, brakingTime;

            public void Sample(float time)
            {
                if (duration <= 0f) return;
                if (time >= start + duration)
                {
                    position = destination;
                    return;
                }

                // 对梯形速度曲线积分。按总面积归一化，保证短段和跨帧采样也准时到达。
                float elapsed = Mathf.Max(0f, time - start);
                float remaining = duration - elapsed;
                float area = duration - 0.5f * (accelerationTime + brakingTime);
                float distance;
                if (elapsed < accelerationTime)
                    distance = 0.5f * elapsed * elapsed / accelerationTime;
                else if (remaining < brakingTime && brakingTime > 0f)
                    distance = area - 0.5f * remaining * remaining / brakingTime;
                else
                    distance = elapsed - 0.5f * accelerationTime;
                position = Vector3.Lerp(origin, destination, distance / area);
            }

            public void Apply(ActorCue cue, bool continues)
            {
                switch (cue.action)
                {
                    case ActorAction.MoveTo:
                        Sample(cue.time);
                        origin = position;
                        destination = cue.destination.ToVector3Shifted();
                        Vector3 delta = destination - origin;
                        if (delta.x != 0 || delta.z != 0)
                            pawn.Rotation = Mathf.Abs(delta.x) > Mathf.Abs(delta.z)
                                ? (delta.x > 0 ? Rot4.East : Rot4.West)
                                : (delta.z > 0 ? Rot4.North : Rot4.South);
                        // 原版 PawnTweener 常速下约 0.18 秒的响应时间，对应线性加速段的一半。
                        float ramp = Mathf.Min(0.36f, cue.duration * 0.5f);
                        bool moving = duration > 0f && cue.time <= start + duration + 0.0001f && origin != destination;
                        accelerationTime = moving ? 0f : ramp;
                        brakingTime = continues ? 0f : ramp;
                        start = cue.time;
                        duration = cue.duration;
                        if (duration == 0) position = destination;
                        break;
                    case ActorAction.Face: pawn.Rotation = cue.rotation; break;
                    case ActorAction.Draft: drafted = true; break;
                    case ActorAction.Undraft: drafted = false; break;
                }
            }
        }

        private readonly Game game = Current.Game;
        private readonly Map source;
        private readonly Dictionary<string, Performer> cast = new(StringComparer.OrdinalIgnoreCase);
        private ActorCue[] cues;
        private bool[] continuesMovement;
        private int next;
        public Map Map { get; private set; }

        public CutsceneStage(Map source) => this.source = source;

        public void Load(CutsceneDef def, CutsceneContext context)
        {
            var scene = def.scene;
            scene.Validate();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in def.actors)
                if (a == null || string.IsNullOrWhiteSpace(a.id) || !ids.Add(a.id) || a.kind == null ||
                    !scene.Contains(a.cell) || (a.equipment != null && (!a.equipment.IsWeapon ||
                    a.equipment.MadeFromStuff != (a.stuff != null) || (a.stuff != null && a.stuff.stuffProps?.CanMake(a.equipment) != true))))
                    throw new ArgumentException("Invalid stage actor, duplicate id or incompatible equipment.");
            foreach (var c in def.actorTrack)
                if (c == null || !ids.Contains(c.actor) || !float.IsFinite(c.time + c.duration) ||
                    c.time < 0 || c.duration < 0 || (c.action == ActorAction.MoveTo && !scene.Contains(c.destination)))
                    throw new ArgumentException("Invalid actor cue, unknown actor or destination outside stage.");
            cues = def.actorTrack.OrderBy(c => c.time).ToArray();
            // 只看同一演员的下一段移动，忽略中间的转向、外观变化和其他演员。
            continuesMovement = new bool[cues.Length];
            var nextMove = new Dictionary<string, ActorCue>(StringComparer.OrdinalIgnoreCase);
            for (int i = cues.Length - 1; i >= 0; i--)
            {
                ActorCue cue = cues[i];
                if (cue.action != ActorAction.MoveTo) continue;
                continuesMovement[i] = nextMove.TryGetValue(cue.actor, out var following)
                    && following.duration > 0f && following.time <= cue.time + cue.duration + 0.0001f
                    && following.destination != cue.destination;
                nextMove[cue.actor] = cue;
            }

            if (!source.Tile.Valid || game.Maps.Count >= 127)
                throw new InvalidOperationException("Stage needs a valid world tile and an available map slot.");
            var generator = DefDatabase<MapGeneratorDef>.GetNamed("CF_StageGenerator");
            var parent = (PocketMapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.PocketMap);
            parent.sourceMap = source;
            // Surface pocket maps still sample world temperatures during FinalizeInit.
            parent.Tile = source.Tile;
            parent.mapGenerator = generator;
            // Capture ownership before content generation so a failed layout can also be removed.
            MapGenerator.GenerateMap(new IntVec3(scene.width, 1, scene.height), parent, generator,
                extraInitBeforeContentGen: map => { Map = map; scene.Build(map); }, isPocketMap: true);
            Find.World.pocketMaps.Add(parent);
            context.TargetMap = Map;

            foreach (var a in def.actors)
            {
                Rand.PushState(a.seed);
                try
                {
                    var p = new Performer { position = a.cell.ToVector3Shifted(), drafted = a.drafted };
                    cast.Add(a.id, p);
                    p.pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(a.kind,
                        forceGenerateNewPawn: true, canGeneratePawnRelations: false, fixedGender: a.gender,
                        allowFood: false, forbidAnyTitle: true, dontGiveWeapon: true));
                    p.pawn.Rotation = a.rotation;
                    if (a.equipment != null)
                        p.equipment = (ThingWithComps)ThingMaker.MakeThing(a.equipment, a.stuff);
                    context.BindActor(a.id, p.pawn, a.name ?? a.id);
                }
                finally { Rand.PopState(); }
            }
            Update(0, context);
        }

        public void Update(float time, CutsceneContext context)
        {
            while (next < cues.Length && cues[next].time <= time)
            {
                var cue = cues[next];
                cast[cue.actor].Apply(cue, continuesMovement[next]);
                next++;
            }
            foreach (var (id, p) in cast)
            {
                p.Sample(time);
                context.WithTarget(id, p.position);
            }
        }

        public void Draw()
        {
            foreach (var p in cast.Values)
            {
                var pos = p.position;
                pos.y = AltitudeLayer.Pawn.AltitudeFor();
                var facing = p.pawn.Rotation;
                p.pawn.Drawer.renderer.RenderPawnAt(pos, facing, neverAimWeapon: true);
                if (p.drafted && p.equipment != null)
                    PawnRenderUtility.DrawCarriedWeapon(p.equipment,
                        pos.WithYOffset(PawnRenderUtility.AltitudeForLayer(facing == Rot4.North ? -10 : 90)),
                        facing, p.pawn.ageTracker.CurLifeStage.equipmentDrawDistanceFactor);
            }
        }

        public void Dispose()
        {
            if (Current.Game != game) return;
            foreach (var p in cast.Values)
            {
                try
                {
                    if (p.pawn != null) Find.WorldPawns.PassToWorld(p.pawn, PawnDiscardDecideMode.Discard);
                }
                catch (Exception e) { Log.Error($"[CutsceneFramework] Actor cleanup failed: {e}"); }
            }
            cast.Clear();
            if (Map == null || !game.Maps.Contains(Map)) return;
            if (game.CurrentMap == Map && game.Maps.Contains(source)) game.CurrentMap = source;
            Find.World.pocketMaps.Remove((PocketMapParent)Map.Parent);
            game.DeinitAndRemoveMap(Map, notifyPlayer: false);
            Map = null;
        }
    }
}
