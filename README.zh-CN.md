# Codex Thread Meter · 会话用量悬浮窗

切换聊天，直接看这个会话用了多少 Token、缓存命中了多少、本周会员费大约分摊了多少。适用于 Windows 版 ChatGPT 桌面端里的 Codex。

[English](README.md) · [下载 Windows x64 版](https://github.com/JINHU-PACKET/codex-thread-meter/releases/latest)

<img src="demo-zh.png" width="338" alt="悬浮窗示例，显示会话用量、每周额度与套餐折算金额">

*上图由程序用虚构数据渲染。*

## 三步使用

1. 准备 Windows x64、.NET Framework 4.8 和 [Node.js](https://nodejs.org/)，在 PowerShell 安装并验证 [ccusage](https://github.com/ccusage/ccusage)。

   ```powershell
   npm.cmd install -g ccusage@20.1.4
   ccusage.cmd codex session --offline --no-cost
   ```

2. 下载发行版 ZIP，解压后运行 **ThreadMeter.exe**。程序未签名，可先比对 SHA-256 或在源码目录执行 `.\build.ps1` 自行编译。
3. 回到 ChatGPT 桌面端的 Codex 对话。点击进度条下的套餐名称，选择自动、Plus $20、Pro $100 或 Pro $200。选择只影响本地估算。

## 怎么看

- **会话明细** 区分未缓存输入、缓存读取和输出。推理已包含在输出中。长会话拆成多段日志后，按原会话 ID 合并计算。
- **切换** 自动匹配当前可见标题。遇到重名可搜索标题或 ID 手动选择，点列名可按费用排序。切换聊天或离开应用后恢复跟随。
- **窗口** 每 5 秒刷新。拖动定位，点减号收起，点叉退出。最小化、切到其他软件或关闭 ChatGPT 时隐藏并在后台等待。
- **本周额度** 读取最近可用的七天限额记录，独立的五小时限额不在这里显示。没有本地记录的普通网页对话无法统计。

## 费用为什么是估算？

以 Pro $100 为例，平均周预算为 100 × 12 ÷ 52 ≈ 23.08 美元。用掉 39% 对应 9 美元。再根据本机各会话的模型、未缓存输入、缓存读取和输出，参考 [OpenAI 积分费率](https://help.openai.com/en/articles/12642688-chatgpt-rate-card-for-plus-pro-and-business) 分配权重。

这笔钱代表会员费分摊，不会产生额外扣费。跨设备、其他产品用量也会分摊到本机。统计起点按接近重置时刻的日期边界近似处理。未知模型暂停分摊，未知速度按标准档估算。建议一个日志目录对应一个账号。

## 隐私和排错

程序通过 Windows 辅助功能读取当前窗口的文档标题，离线调用 ccusage，无需 API Key。只保存套餐偏好。反馈问题时请隐藏聊天标题和 ID，勿上传原始日志。

可用 `--zh` 或 `--en` 指定语言。自定义 npm 目录可将 `THREAD_METER_CCUSAGE` 指向可信的原生 ccusage.exe。支持单一 CODEX_HOME 目录。独立项目，与 OpenAI 无隶属关系。

[MIT 许可证](LICENSE)

