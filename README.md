# 克喵 · Windows 桌面宠物

一只戴小礼帽的黑色猫猫虫桌宠。它会睡觉、数金币、讨饭、摸鱼、安慰你，也能通过本地 Ollama 或 OpenAI 兼容接口聊天。

## 下载克喵 v2.0.1

适用于 Windows 10 / 11 x64，内置 .NET 运行环境。任选一种即可。

- **[下载安装版（推荐）](https://github.com/zxcly/KleinCat-Desktop-Pet/releases/download/v2.0.1/KleinCat-Setup-x64.exe)**，双击运行，可创建桌面快捷方式。安装程序尚未数字签名。
- **[下载便携版](https://github.com/zxcly/KleinCat-Desktop-Pet/releases/download/v2.0.1/KleinCat-Portable-x64.zip)**，解压整个压缩包后，双击 `app` 文件夹里的 `克喵.exe`。

升级前请从系统托盘退出旧版并备份 `data` 文件夹。新安装不会自动迁移存档。普通互动可以离线使用，AI 聊天需要另行配置模型。

[查看更新说明与 SHA-256 校验值](https://github.com/zxcly/KleinCat-Desktop-Pet/releases/tag/v2.0.1)

![克喵预览](docs/preview.png)

[▶ 观看早期版本演示](docs/克喵功能演示.mp4)

## 快速上手

克喵只保留黑猫形态。单击捏脸，双击聊天，按住拖动，右键打开菜单。

| 想做什么 | 操作 |
| --- | --- |
| 让克喵在桌面爬行 | 右键「外观、提醒与设置」，勾选「猫猫虫蠕动」 |
| 陪你打字 | 右键「跟打与机械键音」，可单独静音，也可关闭跟打 |
| 听一段旧事 | 右键「听克莱恩聊聊」，七个离线话题共 28 句原创对白 |
| 找文件 | Ctrl + Alt + F，在所选目录按文件名查找，双击定位 |
| 记待办 | Ctrl + Alt + T，可设提醒，勾选完成 |
| 改人设或切换模型 | 双击进入聊天，在「模型设置」里选择或恢复克莱恩人设 |

快捷键被占用时也可以使用右键菜单。到期提醒需要克喵运行，手动睡眠期间会延后。跟打只使用键盘活动通知，不读取或记录按键内容。

## 功能

- 透明置顶桌宠，可拖动、缩放和在桌面游走
- 多种睡姿、猫猫虫蠕动、摸摸、捏脸、提溜后颈等互动
- 甜冰茶、金币、要饭、偷钱与不同心情反应
- 三餐、睡觉和护眼休息提醒
- 文字与 Windows 语音输入
- 免费本地 Ollama 模型与 OpenAI 兼容 API 切换
- 可选 EPUB 本地检索，让克喵自然地回忆小说人物与经历

## 运行与编译

从源码编译需要 Windows 10/11 和 .NET 10 SDK。

```powershell
dotnet restore src/KleinPet.csproj
dotnet run --project src/KleinPet.csproj
```

发布 Windows x64 便携版：

```powershell
dotnet publish src/KleinPet.csproj -c Release -r win-x64 --self-contained true -o publish
```

可用 `dotnet run --project src/KleinPet.csproj -- --self-test` 检查素材和原有互动。完整离线自检请指定一个新的空目录，避免覆盖已有的测试报告。

```powershell
$check = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
dotnet run --project src/KleinPet.csproj -- --check-upgrade $check.FullName
Get-Content (Join-Path $check.FullName 'checks.txt') -Encoding UTF8
```

## AI 配置

右键托盘里的克喵，打开 AI 模型设置。

- 本地模式默认连接 `http://127.0.0.1:11434`，模型名可自行修改。
- API 模式兼容常见 Chat Completions 接口，新版保存设置时，密钥由当前 Windows 账户加密后写入本机 `data/ai-settings.json`。旧配置请重新保存一次。
- API 密钥、聊天记录和个人配置不会写进源码仓库。

## 可选原著记忆

如果你合法持有相应 EPUB，可自行放到程序目录上一级的 `data/books/诡秘之主.epub`。克喵会在相关聊天中检索少量片段，用来唤起和核对角色记忆。电子书不会包含在本仓库中；API 模式下，检索到的少量相关文字会发送给所选接口。

## 隐私

桌宠动画和日常互动在本地运行。待办、个人设置保存在程序目录上一级的 `data` 中。只有主动发送 AI 聊天消息时，程序才会请求所选模型。本仓库不包含电子书、API 密钥、用户存档或个人聊天。

## 开源与素材授权

程序源代码按照 [MIT License](LICENSE) 开源。图片、图标、动画、视频和角色素材不在 MIT 授权范围内，具体见 [图片与动画素材授权说明](ASSETS-LICENSE.md)。

这是个人制作的非官方同人桌宠项目，角色及原作相关权利归各自权利人所有。本仓库不包含小说电子书；未经相应权利人许可，请不要将视觉素材用于商业用途。

