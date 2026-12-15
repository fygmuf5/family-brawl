using System.Collections.Generic;
using System.Text;

namespace ApexStrike
{
    // =====================================================================================
    //  操作說明的內容：分頁 → 段落。招式指令用箭頭表示 (→ = 朝向對手)，並同時列出
    //  1P (站左邊、面向右) 與 2P (站右邊、面向左) 實際要按的鍵。
    //  連招都用戰鬥模擬實際跑過 (打得到才寫上來)；傷害是對標準體型角色的約略值。
    // =====================================================================================

    public enum GuideKind : byte { Section, Para, Bullet, KeyRow, Move, Combo, Profile }

    public struct GuideItem
    {
        public GuideKind kind;
        public string a, b, c, d;
    }

    public class GuidePage
    {
        public string tab;
        public bool isChar;
        public CharId who;
        public readonly List<GuideItem> items = new List<GuideItem>();

        public GuidePage(string tab) { this.tab = tab; }
        public GuidePage(CharId c) { who = c; isChar = true; tab = Roster.Get(c).name; items.Add(new GuideItem { kind = GuideKind.Profile }); }

        GuidePage Add(GuideKind k, string a, string b = null, string c = null, string d = null)
        {
            items.Add(new GuideItem { kind = k, a = a, b = b, c = c, d = d });
            return this;
        }
        public GuidePage Section(string t) => Add(GuideKind.Section, t);
        public GuidePage Para(string t) => Add(GuideKind.Para, t);
        public GuidePage Bullet(string t) => Add(GuideKind.Bullet, t);
        public GuidePage Key(string act, string p1, string p2) => Add(GuideKind.KeyRow, act, p1, p2);
        /// <summary>招式：名稱、指令、說明。</summary>
        public GuidePage Move(string name, string cmd, string desc) => Add(GuideKind.Move, name, cmd, desc);
        /// <summary>連招：標題、按法 (用 ▶ 分隔)、結果、備註。</summary>
        public GuidePage Combo(string title, string seq, string result, string note = null) => Add(GuideKind.Combo, title, seq, result, note);
    }

    public static class Guide
    {
        /// <summary>按鍵表 (操作說明與暫停畫面共用)：動作、1P、2P。要放在 Pages 前面，Build 會用到。</summary>
        public static readonly (string act, string p1, string p2)[] KeyTable =
        {
            ("移動 / 跳躍 / 蹲下", "W A S D", "方向鍵"),
            ("輕拳", "U", "4"),
            ("重拳", "I", "5"),
            ("輕腳", "J", "1"),
            ("重腳", "K", "2"),
            ("防禦", "L", "0"),
            ("投技 / 丟道具", "H", "3"),
            ("爆氣 / 超必殺", "O", "6"),
            ("側移 (往裡 / 往外)", "Q / E", "7 / 9"),
        };

        public static readonly GuidePage[] Pages = Build();

        public static int PageOf(CharId c)
        {
            for (int i = 0; i < Pages.Length; i++) if (Pages[i].isChar && Pages[i].who == c) return i;
            return 0;
        }

        /// <summary>把指令換成 1P 按鍵 (面向右)，例如「↓↘→+重拳」→「S、S+D、D + I」。</summary>
        public static string Keys1P(string cmd) => Keys(cmd, false);

        /// <summary>把指令換成 2P 按鍵 (面向左，所以前 = ←)，例如「↓↘→+重拳」→「↓、↓+←、← + 5」。</summary>
        public static string Keys2P(string cmd) => Keys(cmd, true);

        static string Keys(string cmd, bool p2)
        {
            if (string.IsNullOrEmpty(cmd)) return "";
            var sb = new StringBuilder();
            int i = 0;
            while (i < cmd.Length)
            {
                char ch = cmd[i];
                string dir = Dir(ch, p2);
                if (dir != null)
                {
                    var run = new List<string>();
                    while (i < cmd.Length && (dir = Dir(cmd[i], p2)) != null) { run.Add(dir); i++; }
                    sb.Append(string.Join("、", run));
                    // 「↓重拳」= 按住方向的同時出招
                    if (i < cmd.Length && Btn(cmd, i, p2, out _) != null) sb.Append(" + ");
                    continue;
                }
                if (ch == '+') { sb.Append(" + "); i++; continue; }
                string b = Btn(cmd, i, p2, out int len);
                if (b != null) { sb.Append(b); i += len; continue; }
                sb.Append(ch); i++;
            }
            return sb.ToString();
        }

        static string Dir(char c, bool p2)
        {
            if (p2)
            {
                switch (c)
                {
                    case '↓': return "↓";
                    case '↑': return "↑";
                    case '→': return "←";
                    case '←': return "→";
                    case '↘': return "↓+←";
                    case '↙': return "↓+→";
                }
                return null;
            }
            switch (c)
            {
                case '↓': return "S";
                case '↑': return "W";
                case '→': return "D";
                case '←': return "A";
                case '↘': return "S+D";
                case '↙': return "S+A";
            }
            return null;
        }

        static readonly (string word, string p1, string p2)[] Buttons =
        {
            ("輕拳", "U", "4"), ("重拳", "I", "5"), ("輕腳", "J", "1"), ("重腳", "K", "2"), ("爆氣鍵", "O", "6"), ("投技鍵", "H", "3"),
        };

        static string Btn(string s, int i, bool p2, out int len)
        {
            foreach (var (w, k1, k2) in Buttons)
                if (string.CompareOrdinal(s, i, w, 0, w.Length) == 0) { len = w.Length; return p2 ? k2 : k1; }
            len = 0;
            return null;
        }

        // ------------------------------------------------------------------ 內容
        static GuidePage[] Build()
        {
            var list = new List<GuidePage>();

            // ===== 基本操作 =====
            var p = new GuidePage("基本操作");
            p.Section("按鍵配置")
             .Key("動作", "1P 鍵盤", "2P 方向鍵＋數字鍵盤");
            foreach (var k in KeyTable) p.Key(k.act, k.p1, k.p2);
            p.Para("2P 的數字都是右邊的數字鍵盤，請開啟 NumLock。")
             .Para("招式指令的 → 代表「朝向對手」。下面的按鍵以開場位置為準：1P 在左邊面向右、2P 在右邊面向左；雙方換邊之後左右相反。");

            p.Section("移動與防禦")
             .Bullet("「前」= 朝向對手的方向，「後」= 遠離對手。")
             .Bullet("連按兩下前 / 後 = 前衝 / 後撤；側移 (1P：Q / E，2P：7 / 9) 可以閃開直線攻擊 (會追蹤的招式閃不掉)。")
             .Bullet("按上 (1P：W，2P：↑) 跳躍，加前 / 後是斜跳；空中可以出拳或踢一次。")
             .Bullet("防禦：按住防禦鍵 (1P：L，2P：0)，或直接按住「後」。")
             .Bullet("攻擊分三種高度：上段可以蹲下閃過；中段要站著防；下段要「蹲下＋防禦」才擋得住。")
             .Bullet("精準防禦：在被打到前一瞬間 (約 3 幀內) 才按防禦，不會被削血，硬直也比較短，可以搶先反擊。")
             .Bullet("一直防禦會累積防禦耐久 (血條下方)，條滿會被破防一段時間。")
             .Bullet("投技 (1P：H，2P：3，或輕拳＋輕腳同時按) 不能防禦；被抓的瞬間馬上按投技鍵可以拆投。");

            p.Section("爆氣與超必殺")
             .Bullet("畫面下方的爆氣能量，打人、被打都會累積。")
             .Bullet("能量滿了按爆氣鍵 (1P：O，2P：6)：把近身的對手震開，接下來 10 秒攻擊力 +10%、任何招式都能接必殺技、削血也可以 KO。")
             .Bullet("爆氣中再按一次爆氣鍵 = 超必殺「家法伺候」：起手無敵、往前大幅突進，基本傷害 280。");

            p.Section("共通招式 (所有角色都會)")
             .Move("刺拳", "輕拳", "上段，全角色最快的拳。可以再按輕拳 / 重拳連打。大人的刺拳打不到弟弟、妹妹。")
             .Move("二連刺拳", "輕拳 ▶ 輕拳", "上段，第二下之後可以接重拳或重腳。")
             .Move("直拳", "重拳", "中段。打中後可以接重腳；在對手出招時打中 (反擊) 會讓對手軟倒。")
             .Move("前踢", "輕腳", "中段，距離不錯，可以接必殺技。")
             .Move("迴旋高踢", "重腳", "上段，打中擊倒，靠牆時會撞牆。")
             .Move("蹲刺拳", "↓輕拳", "下段，出手快、傷害低，可以接必殺技。")
             .Move("蹲身擊腹", "↓重拳", "中段，可以接必殺技；對矮個子也打得很穩。")
             .Move("下段踢", "↓輕腳", "下段，可以接必殺技，被防破綻大。")
             .Move("掃堂腿", "↓重腳", "下段，打中擊倒，被防破綻非常大。")
             .Move("鐵肘", "→重拳", "中段，往前突進，打中會把人撞向牆壁；反擊命中直接擊倒。")
             .Move("膝擊", "→輕腳", "中段，往前突進，可以接必殺技。")
             .Move("昇天腿", "→重腳", "中段，把對手踢到空中，可以接浮空連招。")
             .Move("追蹤鉤拳", "←重拳", "中段，會追蹤側移中的對手，可以接必殺技。")
             .Move("旋風踵落", "←重腳", "上段，會追蹤側移，打中擊倒。")
             .Move("跳躍拳 / 跳躍踢", "跳躍中 拳 / 腳", "每次跳躍限用一次；跳躍踢是中段。")
             .Move("投技", "投技鍵", "不能防禦，基本傷害 140。")
             .Move("沖天拳", "→↓↘+重拳", "全角色共通的對空技，起手無敵，適合打跳過來的對手；被防會吃很大的破綻。");

            p.Section("共通連招")
             .Combo("三連拳", "輕拳 ▶ 輕拳 ▶ 重拳", "3 擊", "大人使用時打不到弟弟、妹妹")
             .Combo("刺拳接高踢", "輕拳 ▶ 輕拳 ▶ 重腳", "3 擊・擊倒", "大人使用時打不到弟弟、妹妹")
             .Combo("直拳接高踢", "重拳 ▶ 重腳", "2 擊・擊倒", "直拳要打中才接得上；大人使用時打不到弟弟、妹妹")
             .Combo("浮空追打", "→重腳 ▶ 重拳 ▶ 重腳", "3 擊", "昇天腿把人踢起來後，等對手落到胸口高度再追打")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊", "最簡單的高傷害浮空連招")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・300 以上", "爆氣中任何招式打中都能直接接超必殺");

            p.Section("連招小技巧")
             .Bullet("在招式「打中或被防的瞬間」輸入下一招就會接上，不用等動作結束。")
             .Bullet("能接必殺技的通常技：刺拳、二連刺拳、直拳、前踢、蹲刺拳、蹲身擊腹、下段踢、膝擊、追蹤鉤拳。")
             .Bullet("搓招 (例如 ↓↘→) 時方向要連續滑過去，最後一個方向和按鍵同時按。");

            p.Section("系統鍵")
             .Bullet("Esc：暫停 / 返回。")
             .Bullet("Alt+Enter：切換視窗 / 全螢幕。主選單和暫停選單的「畫面設定」可以選視窗、視窗化全螢幕、全螢幕和解析度。")
             .Bullet("F8 幀數資訊　F9 鏡頭模式　Shift+F7 判定框。")
             .Bullet("訓練模式：F10 切換木樁動作　F11 存檔　F12 讀檔。")
             .Bullet("天氣切換：F1 晴天　F2 雨天　F3 高溫　F4 寒流　F6 強風　F7 自動輪播　F5 回到本地即時天氣。");
            list.Add(p);

            // ===== 媽媽 =====
            p = new GuidePage(CharId.Mom);
            p.Section("角色特色")
             .Bullet("定位：控場、中距離壓制。遠、中、近距離都有招可以用。")
             .Bullet("傷害倍率 ×1.10，全角色最高；走路速度稍快 (×1.05)。");
            p.Section("必殺技")
             .Move("拖鞋飛鏢", "↓↘→+重拳", "丟出高速拖鞋 (中段，55 傷害)。飛得快、高度壓低，矮個子也打得到；畫面上同時只能有一隻。被防也會削血。")
             .Move("河東獅吼", "↓↙←+重拳", "前方約 1.8 公尺的大範圍聲波 (中段)。打中讓對手暈眩約 0.9 秒，可以走上前追打；被防會削掉大量血量並重創防禦耐久，連續使用很容易破防。")
             .Move("擰耳朵", "↓↘→+輕拳", "往前衝上去擰耳朵 (中段，70 傷害)，打中擊倒。最適合放在連招最後；被防破綻大。");
            p.Section("推薦連招")
             .Combo("基本", "重拳 ▶ ↓↘→+重拳", "2 擊・約 114", "直拳打中或被防都可以接拖鞋，比較安全")
             .Combo("突進擊倒", "→輕腳 ▶ ↓↘→+輕拳", "2 擊・約 122")
             .Combo("蹲拳擊倒", "↓重拳 ▶ ↓↘→+輕拳", "2 擊・約 115", "對矮個子也很穩")
             .Combo("獅吼追擊", "↓↙←+重拳 ▶ (走上前) ↓重拳 ▶ ↓↘→+輕拳", "3 擊・約 148", "進階：獅吼打中後馬上按住前走過去，對手還在暈眩時出招")
             .Combo("浮空追打", "→重腳 ▶ 重拳 ▶ 重腳", "3 擊・約 189")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊・約 169")
             .Combo("三連拳", "輕拳 ▶ 輕拳 ▶ 重拳", "3 擊・約 105", "打不到弟弟、妹妹")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・約 344");
            p.Section("打法重點")
             .Bullet("中距離丟拖鞋逼對手跳或側移；對手跳過來就用沖天拳打下來。")
             .Bullet("對手一直防禦時用河東獅吼削血、累積破防。")
             .Bullet("拖鞋被側移閃掉時破綻不小，近距離不要亂丟。");
            list.Add(p);

            // ===== 爸爸 =====
            p = new GuidePage(CharId.Dad);
            p.Section("角色特色")
             .Bullet("定位：力量型、霸體防禦。體型最大 (身高 ×1.12、體寬 ×1.22)，比較容易被打中。")
             .Bullet("走路慢 (×0.8)，衝刺、側移也比較慢。傷害倍率 ×0.99。")
             .Bullet("超級霸體：重腳 (迴旋高踢)、→重腳 (昇天腿)、老爸鐵山靠、拿折疊椅攻擊時，出招途中被輕攻擊 (傷害 45 以下) 打到不會中斷，只會扣少量血。");
            p.Section("必殺技")
             .Move("老爸鐵山靠", "↓↙←+重腳", "往前大幅突進的肩撞 (中段，95 傷害)，帶超級霸體，打中擊倒並可以撞牆。被防破綻大，小心被反擊。")
             .Move("老爸的威嚴", "↓↙←+輕拳", "反擊架式：擺出架式約 0.4 秒，期間被打中 (投技以外，飛行道具也算) 會自動反擊「家長巴掌」：起手無敵、95 傷害、擊倒並可撞牆；近身出手的對手還會先被嚇呆。架式被投技抓會失敗。");
            p.Section("推薦連招")
             .Combo("基本", "重拳 ▶ ↓↙←+重腳", "2 擊・約 139")
             .Combo("抓側移", "←重拳 ▶ ↓↙←+重腳", "2 擊・約 139", "追蹤鉤拳打得到側移中的對手")
             .Combo("突進", "→輕腳 ▶ ↓↙←+重腳", "2 擊・約 133")
             .Combo("下段起手", "↓輕腳 ▶ ↓↙←+重腳", "2 擊・約 111", "專打一直站著防禦的對手")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊・約 152", "昇天腿有霸體，可以硬吃對手的輕攻擊")
             .Combo("三連拳", "輕拳 ▶ 輕拳 ▶ 重拳", "3 擊・約 95", "打不到弟弟、妹妹")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・約 309");
            p.Section("打法重點")
             .Bullet("不要急著衝；對手用輕攻擊亂按時，用霸體招硬吃再反打。")
             .Bullet("看到對手要出大招，就用「老爸的威嚴」反擊。")
             .Bullet("體型大，下段和浮空連招比較容易被吃到，多注意蹲防。");
            list.Add(p);

            // ===== 哥哥 =====
            p = new GuidePage(CharId.OlderSibling);
            p.Section("角色特色")
             .Bullet("定位：敏捷、投技壓制。手腳長，攻擊距離 +14%；走路、衝刺都快。傷害倍率 ×1.08。")
             .Bullet("投技範圍比別人大，另外有不能拆的指令投。");
            p.Section("必殺技")
             .Move("兄長鎖喉", "↓↘→+輕拳", "指令投：抓住對手鎖喉，165 傷害，比一般投技痛，而且「無法拆投」。不能防禦，但抓空破綻很大。")
             .Move("我要告狀！", "↓↙←+輕拳", "無法防禦的告狀手勢，不會造成傷害。打中後輪流給對手兩種效果：「方向反轉」5 秒 (左右顛倒) 或「無法防禦」3 秒。")
             .Move("滑壘踢", "↓↘→+輕腳", "下段滑行踢，往前滑很遠，打中擊倒；對手要蹲防才擋得住。被防破綻大。");
            p.Section("推薦連招")
             .Combo("基本", "重拳 ▶ ↓↘→+輕腳", "2 擊・約 112")
             .Combo("突進", "→輕腳 ▶ ↓↘→+輕腳", "2 擊・約 105")
             .Combo("下段連下段", "↓輕腳 ▶ ↓↘→+輕腳", "2 擊・約 81", "兩下都是下段，專打站著防禦的對手")
             .Combo("浮空追打", "→重腳 ▶ 重拳 ▶ 重腳", "3 擊・約 185")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊・約 166")
             .Combo("三連拳", "輕拳 ▶ 輕拳 ▶ 重拳", "3 擊・約 103", "打不到弟弟、妹妹")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・約 337");
            p.Section("打法重點")
             .Bullet("告狀成功、對手「無法防禦」時，馬上衝上去打浮空連招。")
             .Bullet("對手防禦很穩就用指令投；對手怕被抓開始亂按時，改用直拳打他。")
             .Bullet("攻擊距離長，在對手打不到的距離用前踢、直拳戳。");
            list.Add(p);

            // ===== 弟弟 =====
            p = new GuidePage(CharId.YoungerSibling);
            p.Section("角色特色")
             .Bullet("定位：高速、混亂閃避。個子矮 (身高 ×0.76)：大人的刺拳完全打不到，跳起來才會被打到。")
             .Bullet("走路 ×1.3、衝刺 ×1.3、側移 ×1.55，全角色最快；攻擊距離比較短 (×0.9)。傷害倍率 ×1.04。")
             .Bullet("打赤腳：踩到樂高比別人痛。");
            p.Section("必殺技")
             .Move("滑壘踢", "↓↘→+輕腳", "下段滑行踢，往前滑很遠，打中擊倒；對手要蹲防才擋得住。被防破綻大。")
             .Move("假哭大法", "↓↙←+輕腳", "蹲下假哭的反擊架式。約 0.5 秒內被打中 (投技以外) 就放聲大哭：附近的對手暈眩約 1.2 秒並被震開，趁機衝過去追打。")
             .Move("撒樂高", "↓↘→+重腳", "在前方地上撒樂高陷阱 (最多 2 組)。任何人踩到都會痛到跳腳、硬直並扣血，自己也會；寒流天氣傷害加倍。");
            p.Section("推薦連招")
             .Combo("基本", "輕腳 ▶ ↓↘→+輕腳", "2 擊・約 93")
             .Combo("直拳滑壘", "重拳 ▶ ↓↘→+輕腳", "2 擊・約 108")
             .Combo("下段連下段", "↓輕腳 ▶ ↓↘→+輕腳", "2 擊・約 78")
             .Combo("三連拳", "輕拳 ▶ 輕拳 ▶ 重拳", "3 擊・約 99", "弟弟的刺拳對所有角色都打得到")
             .Combo("直拳接高踢", "重拳 ▶ 重腳", "2 擊・約 137", "對所有角色都打得到")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊・約 160")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・約 325");
            p.Section("打法重點")
             .Bullet("用速度側移繞到對手旁邊再出手。")
             .Bullet("大人的刺拳打不到你，近距離可以放心纏鬥；但跳起來就會被打到，少跳。")
             .Bullet("先撒樂高封住對手的路線，再用滑壘踢從下面進攻。");
            list.Add(p);

            // ===== 姊姊 =====
            p = new GuidePage(CharId.OlderSister);
            p.Section("角色特色")
             .Bullet("定位：時尚、快攻連段。走路 ×1.12、衝刺 ×1.15、側移 ×1.15。傷害倍率 ×1.06。")
             .Bullet("有近距離暈眩技和會追蹤側移的突進，擅長打完一套再接一套。");
            p.Section("必殺技")
             .Move("自拍閃光", "↓↘→+重拳", "近距離閃光 (中段，30 傷害)，打中讓對手暈眩約 0.7 秒，可以追打。被防也會削血。")
             .Move("甩髮旋風", "↓↙←+重腳", "旋轉突進 (中段，80 傷害)，會追蹤側移，打中擊倒。被防破綻大。")
             .Move("我要告狀！", "↓↙←+輕拳", "無法防禦的告狀手勢，不會造成傷害。打中後輪流給對手兩種效果：「方向反轉」5 秒 (左右顛倒) 或「無法防禦」3 秒。");
            p.Section("推薦連招")
             .Combo("基本", "重拳 ▶ ↓↙←+重腳", "2 擊・約 134")
             .Combo("閃光追擊", "↓↘→+重拳 ▶ (走上前) 重拳 ▶ ↓↙←+重腳", "3 擊・約 152", "閃光打中後按住前走過去，對手還在暈眩時出招")
             .Combo("蹲拳", "↓重拳 ▶ ↓↙←+重腳", "2 擊・約 121")
             .Combo("下段起手", "↓輕腳 ▶ ↓↙←+重腳", "2 擊・約 104")
             .Combo("連打旋風", "輕拳 ▶ 輕拳 ▶ ↓↙←+重腳", "3 擊・約 123", "打不到弟弟、妹妹")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊・約 163")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・約 331");
            p.Section("打法重點")
             .Bullet("甩髮旋風會追蹤，用來抓喜歡側移的對手。")
             .Bullet("被逼到牆邊時用自拍閃光把對手閃暈，再反擊。")
             .Bullet("告狀成功「方向反轉」時對手很難防禦，趕快進攻。");
            list.Add(p);

            // ===== 妹妹 =====
            p = new GuidePage(CharId.YoungerSister);
            p.Section("角色特色")
             .Bullet("定位：遠距離騷擾。個子矮 (身高 ×0.74)：大人的刺拳打不到，跳起來才會被打到。")
             .Bullet("攻擊距離短 (×0.88)，但有大顆飛行道具；走路 ×1.15、側移 ×1.45，很會閃。傷害倍率 ×0.98。")
             .Bullet("打赤腳：踩到樂高比別人痛。");
            p.Section("必殺技")
             .Move("丟娃娃", "↓↘→+重拳", "丟出慢速、大顆的娃娃 (中段，45 傷害)，丟完可以跟在娃娃後面往前壓。畫面上同時只能有一個。")
             .Move("假哭大法", "↓↙←+輕腳", "蹲下假哭的反擊架式。約 0.5 秒內被打中 (投技以外) 就放聲大哭：附近的對手暈眩約 1.2 秒並被震開，趁機衝過去追打。")
             .Move("滑壘踢", "↓↘→+輕腳", "下段滑行踢，往前滑很遠，打中擊倒；對手要蹲防才擋得住。被防破綻大。");
            p.Section("推薦連招")
             .Combo("基本", "重拳 ▶ ↓↘→+輕腳", "2 擊・約 103")
             .Combo("直拳丟娃娃", "重拳 ▶ ↓↘→+重拳", "2 擊・約 94", "打完拉開距離，繼續丟娃娃")
             .Combo("三連拳", "輕拳 ▶ 輕拳 ▶ 重拳", "3 擊・約 93", "妹妹的刺拳對所有角色都打得到")
             .Combo("直拳接高踢", "重拳 ▶ 重腳", "2 擊・約 129", "對所有角色都打得到")
             .Combo("突進", "→輕腳 ▶ ↓↘→+輕腳", "2 擊・約 96")
             .Combo("浮空沖天", "→重腳 ▶ →↓↘+重拳", "2 擊・約 151")
             .Combo("爆氣超必殺", "(爆氣中) 重拳 ▶ 爆氣鍵", "2 擊・約 306");
            p.Section("打法重點")
             .Bullet("保持距離丟娃娃；對手側移靠近時用假哭大法反擊。")
             .Bullet("娃娃飛得慢，可以跟著娃娃一起往前壓。");
            list.Add(p);

            // ===== 道具與天氣 =====
            p = new GuidePage("道具・天氣");
            p.Section("居家道具")
             .Bullet("走過去自動撿起；拿著時輕拳 / 重拳會變成道具攻擊，用到耐久歸零就壞掉。")
             .Bullet("拿著道具按投技鍵 (1P：H，2P：3) = 把道具丟出去。被投技抓到時手上的道具會掉。")
             .Bullet($"開打 {FC.FirstItemFrames / 60} 秒後開始掉道具，之後每 {FC.ItemIntervalFrames / 60} 秒一個。場景裡的每種道具輪流出現，一輪都出過才重新抽。");
            for (int i = 1; i < Items.All.Length; i++)
            {
                var it = Items.All[i];
                if (it.consumable) continue;
                p.Move(it.name, "輕拳 / 重拳", it.desc + $" (招式：{MoveList.Get(it.attack).name}，可用 {it.durability} 次)");
                if (it.type == ItemType.Remote)
                    p.Move("遙控器・暫停鍵", "持遙控器 重拳",
                        $"射出紅外線，命中後對手定住約 {FC.RemotePauseFrames * 10 / 60 / 10f:0.#} 秒 (不扣血，可趁機連段)；可以防禦，對浮空、倒地的對手無效。每按一次扣 {FC.RemotePauseCost} 點耐久。");
            }
            p.Section("能量飲料")
             .Bullet($"每回合開打 {FC.DrinkFirstFrames / 60} 秒後出現在場中央，走過去碰到就自動喝掉，立刻回復 {FC.DrinkMeter * 100 / FC.MaxMeter}% 能量，喝完罐子就消失。")
             .Bullet($"不是武器、不佔手：拿著武器也能喝。爆氣中碰到不會喝 (留給對手搶)。沒人喝的話 {FC.DrinkLife / 60} 秒後消失。")
             .Bullet($"每回合最多 {FC.DrinkPerRound} 罐，場上一次只有一罐；第 1 罐喝掉或消失後，隔 {FC.DrinkRespawnFrames / 60} 秒出第 2 罐。");
            p.Section("場地")
             .Bullet("地上的樂高：踩到會痛到跳腳、硬直並扣血；兒童房的玩具箱會不時倒出樂高。")
             .Bullet("被擊飛撞到家具會把家具撞壞，打人的一方有追擊機會。")
             .Bullet("靠牆被重攻擊打中會撞牆，可以繼續追打。");
            p.Section("天氣 (雙方同時生效)")
             .Move("高溫 (28°C 以上)", "", "爆氣能量累積 +25%；重攻擊收招、衝刺與後撤硬直 +15%。")
             .Move("下雨 (或濕度 80% 以上)", "", "輕型武器 (拖鞋、抱枕、遙控器、媽媽的拖鞋飛鏢) 擊退 +20%；地板變滑，放開方向鍵會往前滑一小段。")
             .Move("寒流 (15°C 以下)", "", "防禦時被削的血和防禦耐久消耗 -15%；普通技出招慢 2 幀，樂高傷害加倍。")
             .Move("強風 (風速 25 km/h 以上)", "", "飛行道具速度 +30%，但會被風吹偏。")
             .Move("舒適 (16~27°C)", "", "移動速度 +10%。")
             .Para("天氣會跟著真實氣象自動更新，預設地點是桃園市龜山區；沒有網路時使用舒適晴天。不想連線的話，到主選單或暫停選單的「天氣設定」切成離線；有中央氣象署授權碼的話，也可以在那裡輸入，改用氣象署測站資料。教學模式中天氣只改變畫面，不影響數值。");
            p.Section("切換天氣 (即時天氣模式都是真實天氣；離線模式改用模擬天氣)")
             .Move("晴天 / 雨天 / 高溫 / 寒流 / 強風", "F1 / F2 / F3 / F4 / F6", "查詢全台各地現在的天氣，找一個「現在真的是這種天氣」的地點，直接套用那裡的真實氣溫、濕度、風速。例如按 F2 會找到台灣現在真的在下雨的地方。全台都沒有這種天氣時 (例如冬天沒有 28°C 以上的地方)，改用最接近的地點並在畫面上說明。")
             .Move("自動輪播", "F7", "每 30 秒自動換一種天氣 (本地 → 晴天 → 雨天 → 高溫 → 寒流 → 強風)，只輪播全台現在真的存在的天氣；再按一次停止。")
             .Move("回到本地天氣", "F5", "停止切換與輪播，回到桃園市龜山區的即時天氣。");
            list.Add(p);

            return list.ToArray();
        }
    }
}
