# VPet 桌宠插件合集

给 [VPet-Simulator（虚拟桌宠模拟器）](https://github.com/LorisYounger/VPet) 写的两个插件。
仓库只放**源码、语言文件、图标和设计文档**，编译产物与素材不入库。

## 插件一览

| 目录 | 插件 | 功能 | 版本 |
| --- | --- | --- | --- |
| `VPet.Plugin.DailyCare/` | 日常关怀（DailyCare） | 定时提醒喝水、起身活动、下班打卡；支持免打扰时段 | 1.01 |
| `VPet.Plugin.VoiceLight/` | 语音关灯（VoiceLight） | 语音唤醒词控制屏幕调暗 / 黑幕遮罩，桌宠语音回话 | 1.00 |

## 目录结构

```
VPet_mod/
├── VPet.Plugin.DailyCare/
│   ├── 1301_日常关怀/          # 插件包结构：info.lps + lang/ + icon.png
│   └── *.cs / *.xaml           # 源码（WPF 设置窗口）
├── VPet.Plugin.VoiceLight/
│   ├── 1302_语音关灯/
│   └── *.cs / *.xaml
├── tools/new-repo.sh           # 终端建 GitHub 仓库的小工具
└── *.md                        # 使用文档、调研笔记
```

`130x_xxx/plugin/` 是 `dotnet build` 时由 csproj 自动拷贝 dll 的目标目录，已在 `.gitignore` 中排除。

## 构建

需要 .NET 8 SDK + WPF（Windows）。

```bash
cd VPet.Plugin.DailyCare
dotnet build -c Release

cd ../VPet.Plugin.VoiceLight
dotnet build -c Release
```

编译完成后 `VPet.Plugin.<Name>.dll` 会自动出现在对应的 `130x_xxx/plugin/` 里；
把整个 `130x_xxx/` 文件夹拷进 VPet 的 `mod/` 目录即可加载。

## 安装

1. 构建，或直接下载 Release 里的 `130x_xxx.zip`
2. 解压到 `%VPet 安装目录%/mod/`（保持 `info.lps` 与 `plugin/` 同级）
3. 重启 VPet，在「设置 → MOD 管理」中启用

## 开发笔记

- `VPet-new-mod-使用文档.md` — VPet 插件开发入门与生命周期要点
- `VPet自带模型接入MOD调研_2026-12-12.md` — 接入大模型聊天能力的调研
- `VPet_MOD_市场调查与选题建议_2026-11-28.md` — 创意工坊选题分析
- `VPet.Plugin.DailyCare/代码解析与逻辑梳理.md` — DailyCare 代码逐层解析

## 许可

MIT
