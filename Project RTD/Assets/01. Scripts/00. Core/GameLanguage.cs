using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectRTD.Core
{
    public enum Language { Korean, English, Japanese, Chinese }

    // Player-facing language, saved between sessions (the first run follows the system language).
    //
    // The game's text is written in Korean in the code; that Korean string is the key. GameLanguage.T("…")
    // returns it as is for Korean and looks up the translation for the other languages. A string with no entry
    // in the table is shown unchanged, so the English HUD words ("STAGE 07", "CLEAR!") stay English everywhere.
    //
    // Colour tags are ignored when matching: "<color=#FFC814>" in the source is written "<c0>", "<c1>"… in the
    // table (numbered in order of appearance), so entries do not depend on the palette.
    public static class GameLanguage
    {
        private const string Key = "Language";
        public static event Action Changed;

        private static int current = -1;

        public static Language Current
        {
            get
            {
                if (current < 0)
                {
                    current = Mathf.Clamp(PlayerPrefs.GetInt(Key, (int)SystemDefault()), 0, Count - 1);
                    if (!Supported((Language)current)) current = (int)Language.English;
                }
                return (Language)current;
            }
            set
            {
                if (value == Current) return;
                current = (int)value;
                PlayerPrefs.SetInt(Key, current);
                PlayerPrefs.Save();
                EnsureFonts();
                Refresh();
                Changed?.Invoke();
            }
        }

        public static int Count => 4;

        /// <summary>The language's own name, for the settings row.</summary>
        public static string NativeName(Language language) => language switch
        {
            Language.Korean => "한국어",
            Language.English => "English",
            Language.Japanese => "日本語",
            _ => "中文"
        };

        public static void Step(int direction)
        {
            int next = (int)Current;
            do next = (next + direction + Count) % Count; while (!Supported((Language)next));
            Current = (Language)next;
        }

        // Japanese and Chinese glyphs come from the player's system fonts, which a browser build cannot read:
        // on WebGL only the languages the game font itself covers are offered.
        public static bool Supported(Language language) =>
            language is Language.Korean or Language.English || Application.platform != RuntimePlatform.WebGLPlayer;

        private static Language SystemDefault() => Application.systemLanguage switch
        {
            SystemLanguage.Korean => Language.Korean,
            SystemLanguage.Japanese => Language.Japanese,
            SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional => Language.Chinese,
            _ => Language.English
        };

        // ---------- lookup ----------

        private static readonly Regex ColorTag = new("<color=[^>]+>", RegexOptions.Compiled);

        /// <summary>The text for the current language; the source itself when it is Korean or has no translation.</summary>
        public static string T(string source)
        {
            if (string.IsNullOrEmpty(source)) return source;
            int column = (int)Current - 1;
            if (column < 0) return source;
            if (Table.TryGetValue(source, out var row)) return row[column] ?? source;
            if (source.IndexOf("<color=", StringComparison.Ordinal) < 0) return source;
            var tags = new List<string>();
            string key = ColorTag.Replace(source, m => { tags.Add(m.Value); return "<c" + (tags.Count - 1) + ">"; });
            if (!Table.TryGetValue(key, out row) || row[column] == null) return source;
            string text = row[column];
            for (int i = 0; i < tags.Count; i++) text = text.Replace("<c" + i + ">", tags[i]);
            return text;
        }

        /// <summary>T(source) with {0}, {1}… filled in.</summary>
        public static string F(string source, params object[] args) => string.Format(T(source), args);

        private static bool Has(string source)
        {
            if (string.IsNullOrEmpty(source)) return false;
            if (Table.ContainsKey(source)) return true;
            if (source.IndexOf("<color=", StringComparison.Ordinal) < 0) return false;
            int n = 0;
            return Table.ContainsKey(ColorTag.Replace(source, _ => "<c" + n++ + ">"));
        }

        // ---------- labels that follow the language while they are on screen ----------

        private sealed class Bound { public TMP_Text label; public string source, shown; }
        private static readonly List<Bound> bound = new();

        /// <summary>Shows T(source) on the label and keeps it up to date when the language changes.</summary>
        public static void Bind(TMP_Text label, string source)
        {
            if (!label) return;
            string text = T(source);
            label.text = text;
            if (!Has(source)) return;
            bound.RemoveAll(b => !b.label || b.label == label);
            bound.Add(new Bound { label = label, source = source, shown = text });
        }

        private static void Refresh()
        {
            bound.RemoveAll(b => !b.label);
            foreach (var b in bound)
            {
                // Something else has written the label since: it is no longer ours to change.
                if (b.label.text != b.shown) continue;
                b.shown = T(b.source);
                b.label.text = b.shown;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            current = -1;
            bound.Clear();
            fontsReady = false;
            ChimeraGroove.Ending.EndingCreditsPlayer.Translate = T;
            SceneManager.sceneLoaded -= TranslateScene;
            SceneManager.sceneLoaded += TranslateScene;
        }

        // Text typed straight into a scene ("파츠를 바꿔 장애물을 넘어요!") is picked up here.
        private static void TranslateScene(Scene scene, LoadSceneMode mode)
        {
            EnsureFonts();
            bound.RemoveAll(b => !b.label);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                    if (Has(label.text)) Bind(label, label.text);
        }

        // ---------- fonts ----------

        private static bool fontsReady;
        private const string SystemFontPrefix = "System ";

        // The game font covers Korean and Latin only. Japanese and Chinese glyphs come from fonts that ship with
        // the player's OS, added as TextMeshPro fallbacks the first time they could be needed.
        private static void EnsureFonts()
        {
            if (fontsReady || Current is Language.Korean or Language.English) return;
            fontsReady = true;
            string[] families = Application.platform is RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor
                ? new[] { "Hiragino Sans", "PingFang SC", "Apple SD Gothic Neo" }
                : new[] { "Yu Gothic UI", "Meiryo", "Microsoft YaHei UI", "Microsoft YaHei", "Malgun Gothic" };
            var fallbacks = TMP_Settings.fallbackFontAssets ?? (TMP_Settings.fallbackFontAssets = new List<TMP_FontAsset>());
            // Entries left from an earlier play session in the editor.
            fallbacks.RemoveAll(f => !f || f.name.StartsWith(SystemFontPrefix, StringComparison.Ordinal));
            foreach (string family in families)
            {
                TMP_FontAsset font = null;
                try { font = TMP_FontAsset.CreateFontAsset(family, "Bold") ?? TMP_FontAsset.CreateFontAsset(family, "Regular"); }
                catch (Exception e) { Debug.LogWarning($"GameLanguage: could not load system font '{family}': {e.Message}"); }
                if (!font) continue;
                font.name = SystemFontPrefix + family;
                font.hideFlags = HideFlags.HideAndDontSave; // never written into the project's TMP Settings asset
                fallbacks.Add(font);
            }
        }

        // ---------- translations: source (Korean) -> English, Japanese, Chinese ----------

        private static readonly Dictionary<string, string[]> Table = new()
        {
            // Settings
            ["언어"] = new[] { "Language", "言語", "语言" },

            // Animals, slots, skills
            ["토끼"] = new[] { "Rabbit", "ウサギ", "兔子" },
            ["곰"] = new[] { "Bear", "クマ", "熊" },
            ["사자"] = new[] { "Lion", "ライオン", "狮子" },
            ["우파루파"] = new[] { "Axolotl", "ウーパールーパー", "六角恐龙" },
            ["오리"] = new[] { "Duck", "アヒル", "鸭子" },
            ["닭"] = new[] { "Chicken", "ニワトリ", "鸡" },
            ["용"] = new[] { "Dragon", "ドラゴン", "龙" },
            ["불사조"] = new[] { "Phoenix", "フェニックス", "凤凰" },
            ["머리"] = new[] { "Head", "頭", "头" },
            ["몸통"] = new[] { "Body", "胴体", "身体" },
            ["다리"] = new[] { "Legs", "脚", "腿" },
            ["날기"] = new[] { "Glide", "滑空", "滑翔" },
            ["수영"] = new[] { "Swim", "水泳", "游泳" },
            ["과학자 통과"] = new[] { "Sneak past scientists", "科学者をすり抜け", "躲过科学家" },
            // "{animal} {slot}" part name, and the comic caption shouted on a reroll
            ["{0} {1}"] = new[] { "{0} {1}", "{0}の{1}", "{0}{1}" },
            ["{0} {1}!"] = new[] { "{0} {1}!", "{0}の{1}！", "{0}{1}！" },

            // Stage
            ["연구소에서 <c0>무사히 탈출</color>하세요!"] = new[] { "<c0>Escape safely</color> from the lab!", "研究所から<c0>無事に脱出</color>しよう！", "从研究所<c0>安全逃脱</color>吧！" },
            ["합성 {0}회"] = new[] { "Rerolls: {0}", "合成 {0}回", "合成 {0}次" },
            ["키가 너무 커요!"] = new[] { "Too tall!", "背が高すぎる！", "太高了！" },
            ["파츠를 바꿔 장애물을 넘어요!"] = new[] { "Swap parts to get past obstacles!", "パーツを変えて障害物をこえよう！", "更换部件越过障碍！" },
            ["GLIDE · 드론을 피해요!"] = new[] { "GLIDE · Dodge the drones!", "GLIDE · ドローンをよけよう！", "GLIDE · 躲开无人机！" },

            // Phone tutorial
            ["이건 <c0><b>키메라 폰</b></color>!\n지금 조합의 능력치를 보여줘요."] = new[]
            {
                "This is the <c0><b>Chimera Phone</b></color>!\nIt shows your current combo's stats.",
                "これは<c0><b>キメラフォン</b></color>！\n今の組み合わせの能力値がわかるよ。",
                "这是<c0><b>奇美拉手机</b></color>！\n显示当前组合的能力值。"
            },
            ["<c0><b>무게</b></color>\n무거운 조합이면 스위치가 켜져요.\n무거우면 약한 다리가 무너질 수 있어요!"] = new[]
            {
                "<c0><b>Weight</b></color>\nThe switch turns on for a heavy combo.\nToo heavy and weak bridges may collapse!",
                "<c0><b>重さ</b></color>\n重い組み合わせだとスイッチがオンに。\n重いと弱い橋がくずれるかも！",
                "<c0><b>重量</b></color>\n组合较重时开关会打开。\n太重的话脆弱的桥可能会塌！"
            },
            ["<c0><b>힘</b></color>\n3칸을 채우면 무거운 상자를 밀 수 있어요."] = new[]
            {
                "<c0><b>Power</b></color>\nFill all 3 bars to push heavy crates.",
                "<c0><b>パワー</b></color>\n3マスたまると重い箱を押せるよ。",
                "<c0><b>力量</b></color>\n填满3格就能推动重箱子。"
            },
            ["<c0><b>점프</b></color>\n칸이 많을수록 더 높이 뛰어요."] = new[]
            {
                "<c0><b>Jump</b></color>\nThe more bars, the higher you jump.",
                "<c0><b>ジャンプ</b></color>\nマスが多いほど高くとべるよ。",
                "<c0><b>跳跃</b></color>\n格数越多跳得越高。"
            },
            ["<c0><b>특수 능력</b></color> — 수영 · 날기\n가진 능력은 불타오르며 켜져요!\n최대 능력치도 불타요."] = new[]
            {
                "<c0><b>Special skills</b></color> — Swim · Glide\nSkills you have light up in flames!\nMaxed stats burn too.",
                "<c0><b>特殊能力</b></color> — 水泳 · 滑空\n持っている能力は燃え上がって点灯！\n最大の能力値も燃えるよ。",
                "<c0><b>特殊能力</b></color> — 游泳 · 滑翔\n拥有的能力会燃烧着亮起！\n满级的能力值也会燃烧。"
            },
            ["지금 <c0><b>스테이지</b></color>와\n이번 방을 통과하는 <c1><b>목표</b></color>예요."] = new[]
            {
                "This is the current <c0><b>stage</b></color>\nand the <c1><b>goal</b></color> for clearing this room.",
                "今の<c0><b>ステージ</b></color>と\nこの部屋をクリアする<c1><b>目標</b></color>だよ。",
                "这是当前的<c0><b>关卡</b></color>\n和通过这个房间的<c1><b>目标</b></color>。"
            },
            ["<c0><b>R</b></color> 로 새 조합을 뽑아요!\n<c1><b>A/D</b></color> 이동,  <c2><b>SPACE</b></color> 점프 · 활공"] = new[]
            {
                "Press <c0><b>R</b></color> for a new combo!\n<c1><b>A/D</b></color> Move,  <c2><b>SPACE</b></color> Jump · Glide",
                "<c0><b>R</b></color> で新しい組み合わせを引こう！\n<c1><b>A/D</b></color> 移動,  <c2><b>SPACE</b></color> ジャンプ · 滑空",
                "按 <c0><b>R</b></color> 抽取新组合！\n<c1><b>A/D</b></color> 移动,  <c2><b>SPACE</b></color> 跳跃 · 滑翔"
            },
            ["{0}/{1}   SPACE ▶   TAB 건너뛰기"] = new[] { "{0}/{1}   SPACE ▶   TAB Skip", "{0}/{1}   SPACE ▶   TAB スキップ", "{0}/{1}   SPACE ▶   TAB 跳过" },
            ["{0}/{1}   SPACE  시작!"] = new[] { "{0}/{1}   SPACE  Start!", "{0}/{1}   SPACE  スタート！", "{0}/{1}   SPACE  开始！" },

            // Tutorial room cards
            ["높이 뛰기"] = new[] { "High Jump", "ハイジャンプ", "高跳" },
            ["점프 레벨:"] = new[] { "Jump level:", "ジャンプレベル:", "跳跃等级:" },
            ["몸이 <c0>가벼울수록</color> 높이 뛰어요.\n<c1>우파루파 · 토끼</color> 파츠를 모아보세요."] = new[]
            {
                "The <c0>lighter</color> you are, the higher you jump.\nCollect <c1>Axolotl · Rabbit</color> parts.",
                "体が<c0>軽いほど</color>高くとべるよ。\n<c1>ウーパールーパー · ウサギ</color>のパーツを集めよう。",
                "身体<c0>越轻</color>跳得越高。\n收集<c1>六角恐龙 · 兔子</color>部件吧。"
            },
            ["낮은 천장"] = new[] { "Low Ceiling", "低い天井", "低矮天花板" },
            ["키:"] = new[] { "Height:", "高さ:", "身高:" },
            ["<c0>3+</color> → <c1>2 이하</color>"] = new[] { "<c0>3+</color> → <c1>2 or less</color>", "<c0>3+</color> → <c1>2以下</color>", "<c0>3+</color> → <c1>2以下</color>" },
            ["<c0>작은 머리와 다리</color>만 지나갈 수 있어요.\n<c1>우파루파 · 토끼 · 오리</color> 추천."] = new[]
            {
                "Only a <c0>small head and legs</color> can get through.\n<c1>Axolotl · Rabbit · Duck</color> recommended.",
                "<c0>小さな頭と脚</color>だけが通れるよ。\n<c1>ウーパールーパー · ウサギ · アヒル</color>がおすすめ。",
                "只有<c0>小小的头和腿</color>才能通过。\n推荐<c1>六角恐龙 · 兔子 · 鸭子</color>。"
            },
            ["물 건너기"] = new[] { "Cross the Water", "水をわたる", "渡水" },
            ["수영:"] = new[] { "Swim:", "水泳:", "游泳:" },
            ["<c0>불가</color> → <c1>가능</color>"] = new[] { "<c0>No</color> → <c1>Yes</color>", "<c0>不可</color> → <c1>可能</color>", "<c0>不能</color> → <c1>可以</color>" },
            ["<c0>물에 뜨는 몸통</color>이 필요해요.\n<c1>오리 · 우파루파</color> 몸통 추천."] = new[]
            {
                "You need a <c0>body that floats</color>.\n<c1>Duck · Axolotl</color> body recommended.",
                "<c0>水にうく胴体</color>が必要だよ。\n<c1>アヒル · ウーパールーパー</color>の胴体がおすすめ。",
                "需要<c0>能浮在水上的身体</color>。\n推荐<c1>鸭子 · 六角恐龙</color>的身体。"
            },
            ["다시 조합"] = new[] { "Reroll", "組み直す", "重新组合" },

            // Parts book
            ["파츠 도감   <c0>{0}</color> / {1}"] = new[] { "PARTS BOOK   <c0>{0}</color> / {1}", "パーツ図鑑   <c0>{0}</color> / {1}", "部件图鉴   <c0>{0}</color> / {1}" },
            ["전설 조합"] = new[] { "Legendary combo", "伝説の組み合わせ", "传说组合" },
            ["리롤 1,000번에 한 번     점프 <c0>3</color>     힘 <c1>3</color>"] = new[]
            {
                "1 in 1,000 rerolls     Jump <c0>3</color>     Power <c1>3</color>",
                "リロール1,000回に1回     ジャンプ <c0>3</color>     パワー <c1>3</color>",
                "每1,000次重掷出现一次     跳跃 <c0>3</color>     力量 <c1>3</color>"
            },
            ["능력: <c0>{0}</color>"] = new[] { "Skills: <c0>{0}</color>", "能力: <c0>{0}</color>", "能力: <c0>{0}</color>" },
            ["화염 폭발로 주변 적을 태워요. 스테이지마다 한 번 부활!"] = new[]
            {
                "Burns nearby enemies with a fire blast. Revives once per stage!",
                "炎の爆発でまわりの敵を焼きはらう。ステージごとに一度復活！",
                "用火焰爆炸烧掉周围的敌人。每关可复活一次！"
            },
            ["브레스를 뿜어 앞의 적을 쓸어버려요."] = new[] { "Breathes fire to sweep away the enemies ahead.", "ブレスで前方の敵をなぎはらう。", "喷出吐息，横扫前方的敌人。" },
            ["<c0>아주 낮은 확률로 나타나는 전설의 조합… 모든 능력을 가졌다고 해요.</color>"] = new[]
            {
                "<c0>A legendary combo that appears very rarely… They say it has every skill.</color>",
                "<c0>ごくまれに現れる伝説の組み合わせ… すべての能力を持つらしい。</color>",
                "<c0>极低概率出现的传说组合……据说拥有全部能力。</color>"
            },
            ["<c0>아직 얻지 못한 파츠예요. R로 조합을 바꿔 찾아보세요!</color>"] = new[]
            {
                "<c0>You haven't found this part yet. Press R to reroll and look for it!</color>",
                "<c0>まだ手に入れていないパーツ。Rで組み合わせを変えて探そう！</color>",
                "<c0>还没获得的部件。按R更换组合来寻找吧！</color>"
            },
            ["무게"] = new[] { "Weight", "重さ", "重量" },
            ["키"] = new[] { "Height", "高さ", "身高" },
            ["가벼워서 점프가 높아져요."] = new[] { "Light, so you jump higher.", "軽いのでジャンプが高くなる。", "很轻，跳得更高。" },
            ["묵직해서 힘이 세져요."] = new[] { "Heavy, so you get stronger.", "ずっしり重くてパワーが上がる。", "很重，力量更强。" },
            ["균형 잡힌 파츠예요."] = new[] { "A well-balanced part.", "バランスのとれたパーツ。", "均衡的部件。" },
            ["<c0>A / D  또는  ← →  이동        TAB  닫기</color>"] = new[]
            {
                "<c0>A / D  or  ← →  Move        TAB  Close</color>",
                "<c0>A / D  または  ← →  移動        TAB  閉じる</color>",
                "<c0>A / D  或  ← →  移动        TAB  关闭</color>"
            },

            // Ending credits
            ["팀명"] = new[] { "Team", "チーム名", "队名" },
            ["팀장 겸 기획자"] = new[] { "Team Lead & Designer", "リーダー兼プランナー", "队长兼策划" },
            ["아트"] = new[] { "Art", "アート", "美术" },
            ["프로그래머"] = new[] { "Programmer", "プログラマー", "程序" },
        };
    }
}
