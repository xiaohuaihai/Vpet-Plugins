# VPet 插件脚手架 new-mod.py 使用文档

> 脚本位置：`C:\Users\ZMY\.workbuddy\skills\vpet-mod-dev\scripts\new-mod.py`
> 用途：一键生成可直接编译、可被 VPet（虚拟桌宠模拟器）宿主正确加载的插件 MOD 工程。

---

## 一、基本命令

```bash
python new-mod.py --name MyMod --cn-name 我的模组 --num 1300 \
    --author 小铃铛 --intro-cn 一句话介绍 --dir D:\Mods
```

最少只需两个参数：

```bash
python new-mod.py --name MyMod --num 1300
```

（其余参数走默认值，在当前目录生成）

---

## 二、参数详解

| 参数 | 必填 | 默认值 | 说明 |
|---|---|---|---|
| `--name` | ✅ | 无 | 英文工程名。**只允许字母开头、字母数字组合**（正则 `[A-Za-z][A-Za-z0-9]*`），如 `MyMod`、`DemoClock` |
| `--num` | ✅ | 无 | 四位编号，如 `1300`。用于发布目录名（`1300_我的模组`），**不要与已有 mod 冲突** |
| `--cn-name` | ❌ | 同 `--name` | 中文名。会显示在宿主模组列表和桌宠菜单里；含中文时发布目录名用中文名 |
| `--author` | ❌ | `小铃铛·MadeSpark` | 作者名，写入 info.lps |
| `--intro-cn` | ❌ | `「中文名」：一个虚拟桌宠模拟器插件。` | 一句话介绍，写入 info.lps 的 intro |
| `--authorid` | ❌ | `1427082406` | 作者数字 ID，写入 info.lps |
| `--dir` | ❌ | `.`（当前目录） | 输出根目录。工程最终生成在 `<dir>/VPet.Plugin.<name>/` |

**校验规则（不符直接报错退出）：**
- `--name` 违规 → `[X] --name 只允许字母开头、字母数字组合`
- `--num` 非 4 位数字 → `[X] --num 必须是四位数字`
- 目标目录已存在 → `[X] 目标已存在`（不覆盖，需先删除或换目录/换名）

---

## 三、生成内容

以 `--name MyMod --cn-name 我的模组 --num 1300` 为例：

```
VPet.Plugin.MyMod/
├── VPet.Plugin.MyMod.sln          # 独立生成的 GUID，双击 VS 可直接打开
├── VPet.Plugin.MyMod.csproj       # net8.0-windows + WPF，已引用 NuGet 依赖
├── MyModPlugin.cs                 # 插件主类（MainPlugin 直接子类，含 LoadPlugin/Setting/LoadDIY）
├── Setting.cs                     # 设置类（继承 Line，宿主持久化，含 Enabled 示例字段）
├── winSetting.xaml / .xaml.cs     # 设置窗口（宿主风格主题 + 多语言标记）
├── ModStorage.cs                  # 数据目录工具类（优先宿主接口，失败回退 ModData/）
└── 1300_我的模组/                 # 发布目录
    ├── info.lps                   # 模组身份信息（四语种 lang 段齐全）
    ├── icon.png                   # 模板占位图标（发布前替换）
    ├── lang/                      # en / zh-Hans / zh-Hant / zh-TW 四份多语言文件
    └── plugin/                    # 空目录，构建后自动填充 dll/pdb
```

**csproj 已自动处理的要点：**
- NuGet 依赖：`LinePutScript 1.11.9`、`LinePutScript.Localization.WPF 1.0.7`、`Microsoft.CSharp 4.7.0`、`VPet-Simulator.Windows.Interface 1.1.0.50`
- 已把发布目录从编译排除（`Compile/EmbeddedResource/None/Page Remove`），避免重复编译报错
- 内置构建后自动拷贝 Target：`dotnet build` 后 dll/pdb 自动进入发布目录的 `plugin\`

---

## 四、生成后的完整流程（四步）

```bash
# 1. 生成工程
python new-mod.py --name MyClock --cn-name 桌面时钟 --num 1350 --dir D:\VPetMods

# 2. 构建（cd 到工程根目录）
cd /d D:\VPetMods\VPet.Plugin.MyClock
dotnet build -c Release          # 或在 Visual Studio 里 F6

# 3. 安装：把「1350_桌面时钟」整个文件夹拷进桌宠模组文件夹
#    （宿主里：设置 → 模组 → 打开模组文件夹）

# 4. 重启桌宠，在模组管理中启用
```

构建成功后不需要手动拷 dll——csproj 的 Target 会自动把 `VPet.Plugin.MyClock.dll/.pdb` 放进 `1350_桌面时钟\plugin\`。

---

## 五、生成后必做的三件事

脚本结束时会输出提醒，务必完成：

1. **替换图标**：`icon.png` 目前是模板占位图，发布前换成正式图标（512×512 建议）
2. **补齐翻译**：`info.lps` 的 intro 段和 `lang/*.lps` 目前都是占位内容，把英文（en）和繁体（zh-Hant/zh-TW）译文补上
3. **实现功能**：`MyModPlugin.cs` 的 `LoadPlugin()` 里有 `// TODO`，在那里写你的初始化逻辑

---

## 六、常见问题

| 问题 | 原因 / 处理 |
|---|---|
| `--name` 带下划线/中文报错 | 脚本只允许字母开头的字母数字。下划线等字符只能体现在 `--cn-name` 或文件夹层面 |
| 提示目标已存在 | 同名工程已生成过。换个 `--dir`、换名，或手动删除旧目录后再跑 |
| 编译报 csproj/xaml 重复编译 | 说明改动 csproj 时删掉了发布目录排除规则，对照重新生成版恢复 4 行 `<Compile Remove=...>` 等 |
| 桌宠不加载插件 | 检查插件类是否 `MainPlugin` **直接**子类（隔代继承不会被反射加载）；再看宿主 Console 日志 |
| 需要依赖其他 mod | 不要在 `LoadPlugin` 里直接依赖（加载顺序按目录名排序不保证），用延迟重试 + 反射探测，见 `references/coding-patterns.md` |

---

## 附：相关参考文档

- 工程结构细节：`skills/vpet-mod-dev/references/project-structure.md`
- 编码模式（生命周期/设置/菜单/窗口/线程/依赖 mod）：`references/coding-patterns.md`
- info.lps 与多语言格式：`references/info-lps-format.md`
