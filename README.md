# Cutscene Framework (RimWorld 1.7 过场动画框架)

一个面向 **RimWorld 1.7 (Waylith / .NET 10)** 的通用过场动画底层框架 Mod。框架本身不包含任何入侵正常游玩的剧情内容，专为下游内容 Mod 提供**电影级运镜、无背景字幕与 RPG 对话演出**能力。

---

## 核心特性

1. **纯净过场动画状态**：触发后自动隐藏全部原版游戏 UI（顶栏殖民者列表、底栏菜单、资源读数、右侧警报、检视面板、弹窗、头顶名字标签以及地图 3D 选中方框/房间高亮），并自动强制暂停游戏世界模拟（`TickManager.ForcePaused`）。
2. **双模式丝滑运镜与任意缩放**：
   - **分段关键帧（`Keyframes`）**：支持 `Linear`、`SmoothStep`、`SmootherStep`、`EaseInOutCubic`、`EaseInOutSine` 等多种缓动曲线与瞬间切镜（`duration = 0`）。
   - **平滑样条曲线（`CatmullRomSpline`）**：采用**离心 Catmull-Rom 样条曲线（Centripetal Catmull-Rom）**连续穿过多个航点，无尖点、无过冲环。
   - **直观缩放控制**：既支持直接设置正交视口尺寸 `size`（标准值 `24`），也支持直观的放大倍率 `zoom`（如 `2.0` = 放大 2 倍近景特写，`0.6` = 拉远广角全景）。
   - **灵活目标绑定**：支持地图格子 `cell`、归一化地图比例 `normalizedPos`（如 `(0.5, 0.5)` 为地图正中心）、精确世界坐标 `worldPos` 以及运行时动态跟随 `Pawn` / `Thing` 的 `targetKey`。
3. **任意位置电影式无背景字幕（`CutsceneSubtitle`）**：
   - 无任何底框背景，采用四向电影描边 + 柔和投影渲染，在雪地、沙漠、火焰或黑夜地表均清晰可读。
   - 支持标准锚点（`BottomCenter`、`Center`、`TopCenter` 等）、**任意归一化屏幕坐标 `screenPos` `(0..1, 0..1)`** 或**世界目标实时屏幕投影 `worldTarget`**。
   - 主副字幕可按指定速度逐字显现，并播放打字机音效。
4. **任意位置 RPG 式文本框（`CutsceneDialogue`）**：
   - 精致双层边框底板、可选发言人名牌（Nameplate）、**殖民者 `Pawn` 实时渲染肖像或自定义贴图立绘**（支持左侧/右侧/隐藏）。
   - **富文本安全打字机效果**：支持 `<b>`、`<i>`、`<color=#FFD966>` 等富文本标签，逐字显现绝不露出半截标签。
   - **可选暂停推进（`waitForInput`）**：到达指定时刻暂停时间轴，可手动推进或通过 `autoAdvanceTimeout` 超时自动推进。可按句设置 `allowInteraction=false`，仅允许超时推进。启用 `independentDialogueTimeline` 后，等待期间镜头和字幕继续播放。
5. **一键 ESC 即刻退出**：过场期间按下 `ESC` 立即退出过场动画并按配置恢复触发前的游戏倍速与镜头状态，同时拦截按键防止误弹出原版主菜单。
6. **黑屏、渐变黑屏与黑屏期间跨场移镜（`CutsceneBlackout`）**：
   - 支持**瞬间硬切黑屏**（`fadeIn = 0`）、**平滑渐变黑屏**（`fadeIn > 0` -> `holdDuration` -> `fadeOut > 0`）以及**闭幕保持黑屏**（`stayUntilEnd = true`）。
   - **黑屏期间镜头可自由改变位置**：黑屏绝不冻结镜头轨道——既可以在 `<blackouts>` 内直接通过 `<cameraTo>` 在全黑瞬间无痕切镜或平滑运镜（实现“画面渐亮时镜头已在丝滑移动”），也可以在 `<cameraTrack>` 中编排任意黑屏期间的移动与缩放（即使在 `CatmullRomSpline` 曲线模式下，硬切点也会自动断开样条切线，绝不拉扯曲线）。
   - 支持分层控制（`coverOverlays = false` 默认允许在黑屏之上显示幕间白字字幕或 RPG 对话框；`coverOverlays = true` 则连同字幕一并遮盖）。

---

## 快速上手（开发模式内置演示）

### 预制剧情地图与临时演员

进入已加载的殖民地，在开发者菜单的 **Cutscene Framework** 分类中选择 **Play XML Demo: Station Stage**。也可调用 `CutsceneManager.Play("CF_Demo_Station")`。完整的 16 秒双人示例见 [CutsceneDefs_Stage.xml](1.7/Defs/CutsceneDefs_Stage.xml)。

1. 新建 `CutsceneFramework.CutsceneMapDef`，填入 `width`、`height`（各 32～400）及基础地形 `ground`。`layout` 按顺序铺设矩形，每项从 `cell` 的 (x,0,z) 向东、北延伸，默认宽高均为 1。`terrain` 用 TerrainDef，`prop` 用建筑 ThingDef，按需指定材料 `stuff` 和朝向 `rotation`。每格放置一次建筑，多格建筑请单独放置，留足空间。
2. 在电影模式的 `CutsceneDef` 里用 `scene` 引用地图 defName。`actors` 每项指定唯一 `id`、PawnKindDef `kind`、起点 `cell`，可选显示名 `name`、生成种子 `seed`、性别 `gender`、朝向 `rotation`、外观装备 `equipment`、材料 `stuff` 和初始征召外观 `drafted`。不同角色建议使用不同种子。外观由当前游戏的角色生成器决定。
3. `actorTrack` 的 `time` 为绝对秒数，`actor` 引用 id。`MoveTo` 按 `duration` 秒直线移到 `destination` 并自动转向，时长 0 为瞬移。默认起步加速、到达前减速，两段各占最多 0.36 秒，短距离动作各不超过总时长的一半。连续的移动会直接经过途经点，需要停步时请在两次移动之间留出时间。下一段移动从该时刻的实际位置开始。需要绕开墙壁时请编排多个途经点。`Face` 用 `rotation` 指定 North、East、South、West。`Draft` 和 `Undraft` 只切换装备显示，演员没有 AI、碰撞或工作任务。
4. 镜头的 `to.targetKey`、头顶字幕的 `worldTarget.targetKey` 及对话的 `speakerKey` 可直接使用演员 id。头顶字幕用 `pixelOffset` 微调，顶部和底部字幕用 `anchor` 的 TopCenter、BottomCenter。用 `typewriterCharsPerSec` 设置逐字速度。

每次播放会创建独立临时地图，暂停模拟，使用会话专属的上下文副本。正常结束、跳过、替换演出或保存前会清理舞台并恢复原地图、镜头和速度。场景布局由 XML 定义，不读取殖民地存档。建议第一帧用时长 0 的镜头定位到舞台。

### 音乐与音效

电影模式可单独使用 `musicTrack`。每项包含绝对秒数 `time`、操作 `action`、渐变秒数 `duration`（默认 0）。同一时刻按 XML 顺序执行。

| action | 效果 |
| --- | --- |
| Play | 接管游戏音乐，立即移除旧演出曲目，按指定时长淡入 `song`（SongDef） |
| CrossFade | 在指定时长内淡出旧曲并淡入新曲 |
| Volume | 将当前曲目调至 `volume`（0～1，默认 1） |
| Stop | 淡出并保持静音 |
| Restore | 立即移除演出音乐，恢复游戏音乐控制 |

Play 和 CrossFade 都支持 `volume` 与 `loop`。音量还受 SongDef 和玩家音乐设置影响。原版音乐在后台静音运行，退出时恢复当时的播放进度。演出等待输入时，音乐继续播放，渐变和切歌随演出时钟推进。音效沿用 `audioTrack` 的 `time` 和 `soundDefName`，可与音乐和打字声同时播放。自动时长只计算事件及渐变的终点，需要留出完整听歌时间时请指定 `totalDuration`。

### 其他演示

1. 在游戏 Mod 列表中启用 `Harmony` 与 `Cutscene Framework`（排在 Harmony 之后）。
2. 进入任意殖民地存档，打开**开发者模式（Development Mode）**。
3. 点击顶栏 **Open debug actions menu**，找到 **`Cutscene Framework`** 分类：
   - **`Play XML Demo: Cinematic Spline + Subtitles + RPG`**：演示纯 XML 定义的 Catmull-Rom 曲线运镜、多位置无背景电影字幕与交互式 RPG 对话框。
   - **`Play XML Demo: Bundled Font`** 用 Mod 自带的思源黑体显示中英文字幕、对话和名牌，并对比常规与加粗字幕。
   - **`Play XML Demo: Dialogue Overlay`** 会用同一句打字机字幕对比左对齐、居中和右对齐，再显示两句 RPG 对话。第一句可点击推进，全文显示 5 秒后也会自动进入第二句。逐字显现时可听到打字机音效，播放时仍可移动镜头、操作游戏 UI 和切换倍速。
   - **`Play XML Demo: Ace Combat Top Subtitles`** 以不暂停游戏的顶栏叠层方式连续播放蓝（我方/殖民者）、绿（盟友）、红（敌人）三条 Ace Combat 风格顶部无线电字幕，并演示显式替换外框符号与绑定当前殖民者姓名。
   - **`Play XML Demo: Independent Dialogue Timeline`** 在第一句等待点击时继续运镜，第 2 秒播放提示音并显示上方字幕，第 5 秒字幕淡出。第二句关闭交互，全文显示 3 秒后自动推进。
   - **`Play Demo: Blackout & Gradient Camera Transition`**：专门演示渐变黑屏 + 全黑无痕跨区切镜、黑屏期间镜头边移动边渐亮、瞬间黑屏 + 黑屏上弹出交互 RPG 对话框。
   - **`Play XML Demo: Blackout Camera Shift`**：演示纯 XML `<blackouts>` 配置渐变黑屏换镜与闭幕黑屏。
   - **`Play C# Builder Demo: Dynamic Colonist Spotlight`**：演示 C# 流式 API 动态抓取当前地图殖民者、2.4x 特写推进、实时角色头像对话、暂停态震屏与多位置对话框。
   - **`Play XML Demo: Stay At Destination On End`** 通过 XML 设置 `restoreCameraOnEnd = false`，将镜头移到地图固定位置并放大到 2 倍。播放约 3 秒，结束后保留该位置与缩放。
   - **`Play Demo: Stay At Destination On End`**：演示 `restoreCameraOnEnd = false`（演出结束后镜头停留在目标处）。
   - **`Log Current Camera Coordinates & Zoom`**：一键在左下角与控制台输出当前镜头格子、世界坐标、地图归一化坐标与当前缩放倍率，方便制作演出时直接取点。

---

## 下游 Mod 接入指南

### 仅对话叠层

在 `CutsceneDef` 中设置 `playbackMode`，即可让现有 Quest、Incident、ThingComp 或 `CutsceneManager.Play` 入口在游戏界面上播放字幕和 RPG 对话。镜头、地图操作和游戏快捷键保持可用。

```xml
<CutsceneFramework.CutsceneDef>
  <defName>MyMod_RadioCall</defName>
  <playbackMode>DialogueOverlay</playbackMode>
  <dialogueOverlaySpeed>UseModSetting</dialogueOverlaySpeed>
  <subtitles>
    <li>
      <duration>2</duration>
      <text>收到一条通讯。</text>
      <typewriterCharsPerSec>12</typewriterCharsPerSec>
    </li>
  </subtitles>
  <dialogues>
    <li>
      <startTime>2</startTime>
      <speaker>通讯员</speaker>
      <text>补给已经抵达。</text>
      <autoAdvanceTimeout>5</autoAdvanceTimeout>
    </li>
  </dialogues>
</CutsceneFramework.CutsceneDef>
```

C# 构建器可以调用 `.AsDialogueOverlay()`，并照常用 `.AddSubtitle(...)`、`.AddDialogue(...)` 和 `.Play(ctx)`。

- `dialogueOverlaySpeed` 默认使用 `UseModSetting`。玩家可在 Mod 设置中选 `KeepCurrent`（默认，保持当前速度）、`Normal`（一倍速）或 `Pause`（暂停）。XML 可直接填写这三个值覆盖 Mod 设置，C# 可将对应的 `DialogueOverlaySpeed` 值传给 `AsDialogueOverlay`。
- 倍速选项在开始时应用一次，玩家可随时改速或解除暂停。默认在结束时恢复叠层自动改过且播放期间未再改变的速度，可通过 `restoreTimeSpeedOnEnd` 关闭恢复。字幕和打字机按真实时间播放。
- 按 `ESC` 关闭叠层。点击对话框可补全打字机或推进台词。字幕与对话可使用屏幕锚点，世界目标在对应地图可见时投影。
- 叠层支持事件回调和音效。运镜、震屏、黑屏、屏幕渐变和宽银幕黑边仅用于电影式过场。`CutsceneManager.IsPlaying` 可查询任一模式的播放状态，`IsCinematicPlaying` 可查询电影式过场是否正在接管游戏。

### Ace Combat 风格顶部字幕（预设模板）

框架内置 **Ace Combat（皇牌空战）风格顶部无线电字幕**预设，默认**不暂停游戏、直接叠层显示**于屏幕顶部居中（叠层模式下自动避开顶栏殖民者头像）：

- **默认配色**：第二行正文为白色；第一行呼号与第二行外框支持红 / 蓝 / 绿三种预设（`aceCombatColor`）：
  - `Red`（红色）：风格上推荐用于**敌人 / 敌对单位**
  - `Blue`（蓝色，默认）：风格上推荐用于**玩家殖民者 / 我方单位**
  - `Green`（绿色）：风格上推荐用于**盟友 / 友军单位**
  - 也可通过 `AceCombatSubtitleColors.ForPawn(pawn)` / `ForFaction(faction)` 按上述推荐风格自动推断颜色。
- **默认外框**：第二行默认使用 `<<` 与 `>>` 作为外框，可通过 `bracketLeft` / `bracketRight` 显式更换（如 `[` / `]`、`「` / `」`），或设为空（XML 中 `<bracketLeft />`）隐藏。
- **自动叠层不暂停**：将 `CutsceneDef` 的 `playbackMode` 设为 `AceCombatOverlay`，或编写仅包含 `<style>AceCombat</style>` 字幕的 `CutsceneDef`，默认均以不暂停游戏（`KeepCurrent`）直接叠层播放；如需在电影式过场中使用，只需在带镜头/舞台的 `CutsceneDef` 字幕条目上设置 `<style>AceCombat</style>`。

XML 示例：

```xml
<CutsceneFramework.CutsceneDef>
  <defName>MyMod_RadioComms</defName>
  <playbackMode>AceCombatOverlay</playbackMode>
  <subtitles>
    <!-- 推荐配色：Blue=玩家殖民者，Green=盟友，Red=敌人 -->
    <li>
      <startTime>0</startTime>
      <duration>4</duration>
      <speaker>AWACS</speaker>
      <text>Just a matter of time before it's checkmate...</text>
      <aceCombatColor>Blue</aceCombatColor>
    </li>
    <li>
      <startTime>4.3</startTime>
      <duration>3.5</duration>
      <speaker>Raider Ace</speaker>
      <text>别得意得太早！</text>
      <aceCombatColor>Red</aceCombatColor>
      <bracketLeft>[</bracketLeft>
      <bracketRight>]</bracketRight>
    </li>
  </subtitles>
</CutsceneFramework.CutsceneDef>
```

C# 快捷调用与构建器示例：

```csharp
// 单条快捷播放（默认不暂停游戏、直接叠层显示）
CutsceneManager.PlayAceCombatSubtitle(
    speaker: "AWACS",
    text: "Just a matter of time before it's checkmate...",
    color: AceCombatSubtitleColor.Blue);

// 多条连续编排（支持自定义外框与按阵营推断颜色）
CutsceneBuilder.CreateAceCombat("MyMod_RadioSeq")
    .AddAceCombatSubtitle(0f, 3.6f, "AWACS", "敌方先遣队已进入射程。", AceCombatSubtitleColor.Blue)
    .AddAceCombatSubtitle(3.9f, 3.4f, "盟军支援", "正在赶往增援！", AceCombatSubtitleColor.Green)
    .AddAceCombatSubtitle(7.6f, 3.4f, "突袭者头目", "碾碎他们！", AceCombatSubtitleColor.Red,
        bracketLeft: "[", bracketRight: "]")
    .Play();
```

### 方式一：XML `CutsceneDef` 定义

```xml
<Defs>
  <CutsceneFramework.CutsceneDef>
    <defName>MyMod_BossIntro</defName>
    <pauseGame>true</pauseGame>
    <restoreCameraOnEnd>true</restoreCameraOnEnd>
    <restoreTimeSpeedOnEnd>true</restoreTimeSpeedOnEnd>
    <allowEscSkip>true</allowEscSkip>
    <showLetterbox>true</showLetterbox>
    <trajectoryMode>Keyframes</trajectoryMode> <!-- 可选 Keyframes 或 CatmullRomSpline -->

    <cameraTrack>
      <!-- 第 1 段：2 秒内从玩家当前镜头平滑推近到动态目标 boss，放大 2.2 倍 -->
      <li>
        <duration>2.0</duration>
        <to>
          <targetKey>boss</targetKey>
        </to>
        <zoom>2.2</zoom>
        <easing>SmootherStep</easing>
      </li>
      <!-- 第 2 段：保持或拉远到 1.2 倍 -->
      <li>
        <duration>1.8</duration>
        <zoom>1.2</zoom>
      </li>
    </cameraTrack>

    <!-- 电影式无背景字幕：可通过 anchor 或 screenPos=(x,y) 放在任意位置 -->
    <subtitles>
      <li>
        <startTime>0.3</startTime>
        <duration>2.0</duration>
        <text>&lt;b&gt;远古机兵苏醒&lt;/b&gt;</text>
        <subText>威胁等级：极高</subText>
        <screenPos>(0.5, 0.22)</screenPos>
        <fontSize>32</fontSize>
      </li>
    </subtitles>

    <!-- RPG 式对话框：到达 2.0 秒暂停时间轴等待点击/空格推进 -->
    <dialogues>
      <li>
        <startTime>2.0</startTime>
        <waitForInput>true</waitForInput>
        <speakerKey>hero</speakerKey>
        <portraitSide>Left</portraitSide>
        <anchor>BottomCenter</anchor>
        <text>全体戒备！正前方发现高能反应！</text>
      </li>
    </dialogues>

    <events>
      <li>
        <time>1.9</time>
        <eventId>BossRoar</eventId>
        <shakeMagnitude>0.25</shakeMagnitude>
        <shakeDuration>0.5</shakeDuration>
      </li>
    </events>

    <!-- 黑屏与渐变黑屏转场：可在全黑期间直接将镜头切往新区域或平滑移动 -->
    <blackouts>
      <li>
        <startTime>3.8</startTime>
        <fadeIn>0.6</fadeIn>         <!-- 0 为瞬间黑屏，>0 为渐变黑屏 -->
        <holdDuration>0.8</holdDuration>
        <fadeOut>0.6</fadeOut>
        <coverOverlays>false</coverOverlays> <!-- false 允许在黑屏上显示字幕或 RPG 框 -->
        <cameraTo>
          <targetKey>hero</targetKey>
        </cameraTo>
        <cameraZoom>1.8</cameraZoom>
        <cameraMoveDuration>0</cameraMoveDuration> <!-- 0=全黑瞬间无痕切镜；>0=黑屏期间平滑运镜 -->
      </li>
    </blackouts>
  </CutsceneFramework.CutsceneDef>
</Defs>
```

在 C# 中触发该 XML 定义并传入运行时角色：

```csharp
using CutsceneFramework;

var ctx = new CutsceneContext()
    .WithTarget("boss", bossThing)
    .WithTarget("hero", leaderPawn) // Pawn 会自动注册同名发言人姓名与实时肖像
    .OnComplete(() => Log.Message("过场正常播完！"))
    .OnCancel(() => Log.Message("玩家按 ESC 跳过了过场！"));

CutsceneManager.Play("MyMod_BossIntro", ctx);
```

---

### 方式二：纯 C# 流式构建器 `CutsceneBuilder`

无需任何 XML，直接在 C# 中链式构建并播放：

```csharp
using CutsceneFramework;
using UnityEngine;

var ctx = new CutsceneContext()
    .WithTarget("hero", colonist)
    .WithVar("PLACE", "北方遗迹");

CutsceneBuilder.Create("MyRuntimeCutscene")
    .Letterbox(true, heightRatio: 0.08f)
    .RestoreCameraOnEnd(true)
    .MoveToTarget("hero", duration: 2.0f, zoom: 2.2f, easing: CutsceneEasing.SmootherStep)
    .AddSubtitle(0.2f, 2.0f, "地点：{PLACE}", normalizedScreenPos: new Vector2(0.2f, 0.18f), fontSize: 26,
        typewriterCharsPerSec: 16f)
    .AddDialogue(
        startTime: 2.0f,
        speakerKey: "hero",
        text: "这里就是信号源所在的位置……",
        waitForInput: true,
        typewriterCharsPerSec: 30f)
    // 渐变黑屏并在全黑掩护下将镜头切往远方坐标（也可设置 cameraMoveDuration > 0 让镜头在黑屏期间平滑移动）
    .BlackoutToCell(new IntVec3(150, 0, 150), fadeIn: 0.6f, holdDuration: 0.8f, fadeOut: 0.6f, zoom: 1.6f)
    .AddEvent(time: 2.0f, eventId: "Arrived", shakeMagnitude: 0.15f)
    .HoldOrZoom(duration: 1.5f, zoom: 1.0f)
    .Play(ctx);
```

### RPG 对话推进

- `waitForInput=true`（默认）时，对话从 `startTime` 开始显示，在 `startTime + duration` 暂停时间轴等待推进，`duration` 默认为 0。
- `allowInteraction=true`（默认）时，玩家可在等待期间点击补全文字或推进台词。电影式过场也支持空格和回车，仅对话叠层需点击框内。
- `autoAdvanceTimeout` 为正数时，时间轴暂停且全文显示后开始按真实秒数计时，到期自动进入下一句或恢复时间轴。默认值为 0，表示等待玩家输入。
- 设置 `allowInteraction=false` 后，打字机按原速度显示，且隐藏继续提示。保留 `waitForInput=true` 并设置正数的 `autoAdvanceTimeout`，该句将仅在超时后推进。XML 可设置 `<allowInteraction>false</allowInteraction>` 和 `<autoAdvanceTimeout>5</autoAdvanceTimeout>`，C# 可用 `.AddDialogue(2f, "补给已经抵达。", allowInteraction: false, autoAdvanceTimeout: 5f)`。
- `waitForInput=false` 时，文本框随时间轴显示 `duration` 秒，`duration` 未设置或小于等于 0 时按 3.5 秒计。此模式的时间轴持续推进。

### 运镜、字幕与独立对话时间轴

镜头、字幕和 RPG 对话各自通过 `startTime` 排程。只要显示时段与运镜重叠，就能同时播放。默认情况下，交互式 RPG 对话等待推进时会暂停整场时间轴。

在 XML 的 `CutsceneDef` 中设置 `<independentDialogueTimeline>true</independentDialogueTimeline>`，或在 C# 中调用 `.WithIndependentDialogueTimeline()`，即可让等待期间的镜头、字幕、转场、音频和事件继续播放。后续 RPG 对话按对话时间轴排程，玩家推进或超时后，该时间轴从暂停处继续。镜头先播完时会停在终点，整场演出等两条时间轴都完成后才结束。

```csharp
CutsceneBuilder.Create("ParallelDialogue")
    .WithIndependentDialogueTimeline()
    .MoveToTarget("hero", duration: 6f, zoom: 1.6f)
    .AddSubtitle(2f, 3f, "西侧哨站", anchor: CutsceneScreenAnchor.TopCenter)
    .AddAudio(2f, "LetterArrive")
    .AddDialogue(0.5f, "等你准备好，我们再继续。", speakerKey: "hero")
    .Play(ctx);
```

### 音效库与定点播放

| 音效 | XML `SoundDef` | C# |
| --- | --- | --- |
| 电影级深沉重击（低音鼓 + 远处撞击回响，约 3.2 秒） | `CF_DeepImpact` | `CutsceneSounds.DeepImpact` |
| 低沉的「轰」声，约 1.7 秒 | `CF_LowBoom` | `CutsceneSounds.LowBoom` |
| 打字机短音 | `CF_TypewriterTick` | `CutsceneSounds.TypewriterTick` |

在 XML 的 `CutsceneDef` 内添加 `audioTrack`，或在 C# 中调用 `.AddAudio(2f, CutsceneSounds.LowBoom)`。每条音频在演出时间轴到达指定秒数时播放一次。电影式过场和仅对话叠层都支持这项功能。

```xml
<audioTrack>
  <li>
    <time>2</time>
    <soundDefName>CF_LowBoom</soundDefName>
  </li>
</audioTrack>
```

需要立即播放时，在游戏主线程调用 `CutsceneSounds.PlayOneShot(CutsceneSounds.LowBoom)`。找不到指定的 `SoundDef` 时返回 `false`。在地图上打开开发者动作，选择 `Cutscene Framework` 下的 `Play Sound: Low Boom` 可试听。

`soundDefName` 和 `PlayOneShot` 都接受原版及下游 Mod 的单次播放 `SoundDef` 名称。自定义 WAV 可放进 Mod 的 `Sounds/` 目录，用 `AudioGrain_Clip` 的 `clipPath` 填写相对路径（省略扩展名），并在子音效上设置 `onCamera=true`。可参考框架自带的 `CF_LowBoom`。

音频跟随镜头和字幕的时间轴。交互等待暂停整场时，尚未触发的音频会等时间轴恢复后再播放。已触发的音频会按原速播完，即使演出先结束。自动总时长至少覆盖最后一个音频的触发时刻。

### 字幕和对话的打字机效果

在字幕或 RPG 对话条目上设置 `typewriterCharsPerSec`，单位为每秒字符数。大于 0 时，主副字幕同时以该速度逐字出现，RPG 对话框逐字显示正文。设为 0 或负数时，整句一次显示。字幕默认整句显示，XML 对话默认每秒 40 字，C# 构建器的便捷重载默认每秒 42 字。Mod 设置中的 **打字机文字显现速度倍率** 同时作用于字幕和对话。定时条目在各自的 `duration` 到期后结束，可结合字数调整速度或时长。

字幕的 `alignment` 控制主副字幕在排版区域内的对齐方式，`anchor` 或 `screenPos` 用于放置这个区域。默认 `MiddleCenter` 会让可见文字围绕中点展开。设为 `MiddleLeft` 会固定左边缘并在右侧追加文字。设为 `MiddleRight` 会固定右边缘，每个新字出现在最右侧，已显现的文字随之左移。XML 示例为 `<alignment>MiddleRight</alignment>`，C# 可用 `AddSubtitle(TextAnchor.MiddleRight, 0f, 4f, "通讯频道已接通", typewriterCharsPerSec: 8f)`。

逐字显现默认播放内置音效 `CF_TypewriterTick`。XML 中填写 `<tickSoundDefName>音效的DefName</tickSoundDefName>` 可更换音效，填写 `<tickSoundDefName />` 可静音。C# 可用 `AddSubtitle(CutsceneSubtitle)` 或 `AddDialogue(CutsceneDialogue)` 传入带 `tickSoundDefName` 的条目，设为 `null` 可静音。点击补全文字时静音。

---

### 方式三：零代码 XML 触发器（Quest / Incident / ThingComp）

- **任务脚本节点 `QuestNode_PlayCutscene`**：可在 `QuestScriptDef` 中监听 `inSignal` 触发 `cutsceneDef`，并在结束时输出 `outSignalCompleted` / `outSignalCancelled` / `outSignalFinished`。
- **叙事者事件 `IncidentWorker_Cutscene`**：在 `IncidentDef` 中设置 `<workerClass>CutsceneFramework.IncidentWorker_Cutscene</workerClass>` 并添加 `CutsceneFramework.CutsceneDefExtension`。
- **建筑/物品组件 `CompProperties_CutsceneTrigger`**：挂在 `ThingDef.comps` 下，支持生成时自动播放（`playOnFirstSpawn`）或选中建筑点击按钮播放（`showGizmo`）。

### 为演出指定字体

字幕、对话正文和发言人名牌默认使用 Mod 自带的思源黑体简体中文版（Regular）。可在 `CutsceneDef` 或单条字幕／对话的 `font` 中明确填写 `CF_SourceHanSans`。玩家安装 Mod 后即可使用，支持中英文混排。

字体按条目、整场演出、内置思源黑体、RimWorld 默认字体的顺序回退。`font` 可以填写已定义的包内字体 `defName`，也可以填写系统字体名（如 `Consolas`）。系统字体随玩家系统而异。发布内容时优先使用包内字体。

```xml
<Defs>
  <CutsceneFramework.CutsceneDef>
    <defName>MyMod_FontExample</defName>
    <playbackMode>DialogueOverlay</playbackMode>
    <font>CF_SourceHanSans</font>
    <subtitles>
      <li>
        <duration>2</duration>
        <text>INCOMING TRANSMISSION</text>
      </li>
    </subtitles>
    <dialogues>
      <li>
        <startTime>2</startTime>
        <speaker>通讯员</speaker>
        <text>补给已经抵达。</text>
      </li>
    </dialogues>
  </CutsceneFramework.CutsceneDef>
</Defs>
```

C# 用 `WithFont` 设置整场字体。单条字幕和对话可通过 `AddSubtitle(CutsceneSubtitle)`、`AddDialogue(CutsceneDialogue)` 传入带 `font` 的条目。

```csharp
CutsceneBuilder.Create("MyMod_FontExample")
    .AsDialogueOverlay()
    .WithFont("CF_SourceHanSans")
    .AddSubtitle(0f, 2f, "INCOMING TRANSMISSION")
    .AddDialogue(new CutsceneDialogue
    {
        startTime = 2f,
        speaker = "通讯员",
        text = "补给已经抵达。"
    })
    .Play();
```

下游 Mod 可把获准分发的 `.otf` 或 `.ttf` 放进自己的 `Fonts` 文件夹（如 `1.7/Fonts/`），再在 `Defs` 中声明字体。`fontFile` 填文件名并保留扩展名。加载时按游戏配置的 Mod 加载目录顺序查找。然后在演出或条目的 `font` 中填写 `MyMod_DialogueFont`。

```xml
<Defs>
  <CutsceneFramework.CutsceneFontDef>
    <defName>MyMod_DialogueFont</defName>
    <fontFile>MyDialogueFont.otf</fontFile>
  </CutsceneFramework.CutsceneFontDef>
</Defs>
```

内置字体来自 [Adobe 思源黑体 2.005R](https://github.com/adobe-fonts/source-han-sans/releases/tag/2.005R)，SIL OFL 1.1 许可证随字体一同放在 `1.7/Fonts/`。

---

## 编译与部署

在项目根目录执行 PowerShell：

```powershell
.\Build.ps1
```

脚本会自动针对本机 RimWorld 1.7 编译 `1.7\Assemblies\CutsceneFramework.dll`，并将完整 Mod 同步部署至 `C:\SteamLibrary\steamapps\common\RimWorld\Mods\CutsceneFramework`（若仅需本地构建不复制，附加 `-SkipDeploy` 参数即可）。
