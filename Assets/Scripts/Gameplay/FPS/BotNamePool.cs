using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class BotNamePool
	{
		private static readonly string[] Names = new string[100]
		{
			"人体描边大师", "夕阳红枪法", "马枪协会荣誉会长", "我枪法真的菜", "刚下载的游戏", "鼠标还没到货", "键盘坏了用脚打", "纯路人刚下机", "手残党求放过", "打不中人专业户",
			"随缘枪法传人", "描边艺术家", "我瞄准的是空气", "子弹都长了眼", "我打的是信仰", "菜鸟互啄选手", "青铜段位体验卡", "我枪法全靠缘分", "打不中人我难受", "我是来送人头的",
			"你枪法真菜啊", "就这还玩FPS", "回炉重造吧", "菜就多练", "你配吗", "弟弟别送", "我奶奶都比你强", "你枪法是体育老师教的", "小学生都比你准", "你搁这描边呢",
			"你这枪法我笑了", "菜得抠脚", "你打的是寂寞", "就这水平也敢排位", "弟弟我教你打", "你枪法不如我奶奶", "你这操作我上我也行", "菜鸡互啄现场", "你配当FPS玩家吗", "弟弟别挣扎了",
			"法老蹦迪中", "吸血鬼养生", "僵尸打太极", "猛男嘤嘤枪", "恶龙奶糖", "刺客煎饼侠", "魔狼王喵喵", "佛祖玩滑板", "哪吒闹海打枪", "孙悟空大闹天宫",
			"猪八戒背媳妇", "沙僧挑担子", "唐僧念经打枪", "白娘子打枪", "许仙拿枪", "法海拿枪", "嫦娥打枪", "玉皇大帝打枪", "王母娘娘打枪", "太上老君打枪",
			"楼下卖煎饼", "隔壁老王", "小区保安", "外卖小哥", "快递小哥", "广场舞大妈", "菜市场大妈", "公交司机", "出租车司机", "地铁安检员",
			"超市收银员", "银行柜员", "医院护士", "学校老师", "公司老板", "程序员加班", "设计师改稿", "销售跑业务", "会计算账", "人事招聘",
			"你礼貌吗", "我裂开了", "绝绝子", "yyds", "栓Q", "芭比Q了", "退退退", "我emo了", "破防了", "躺平了",
			"内卷了", "摆烂了", "卷王", "躺平青年", "干饭人", "打工人", "社畜", "佛系青年", "锦鲤", "锦鲤附体"
		};

		private static string[] _deck;

		public static bool IsReady => _deck != null;

		public static string GetName(int index)
		{
			EnsureDeck();
			return _deck[index % _deck.Length];
		}

		public static void Reset()
		{
			_deck = null;
		}

		private static void EnsureDeck()
		{
			if (_deck == null)
			{
				_deck = (string[])Names.Clone();
				for (int num = _deck.Length - 1; num > 0; num--)
				{
					int num2 = Random.Range(0, num + 1);
					string text = _deck[num];
					_deck[num] = _deck[num2];
					_deck[num2] = text;
				}
			}
		}
	}
}
