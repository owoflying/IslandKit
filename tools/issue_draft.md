# Issue 草稿（提交到 MINIOpenSource/classisland-marketplace，待用户审核）

**标题：**
```
关于 IslandKit 使用 ClassIsland Marketplace 的说明与几点建议
```

**正文：**
```
您好！

先说明来意：我们开发了一个开源插件 IslandKit（MIT 协议，https://github.com/owoflying/IslandKit），
为 ClassIsland 2.1.0.0 提供侧边栏管理、组件库增强、插件市场增强与依赖选择窗口等功能。
其中「插件市场增强」使用了贵项目提供的网页插件市场（ccipx.minisvc.com），
特此说明使用方式，并就我们遇到的一些问题提出建议。感谢贵项目的开源工作（GPL-3.0），
我们已在插件设置页、README 与免责声明中注明来源并致谢。

## 我们的使用方式

- 仅读取网站公开首页内嵌的插件索引数据（Next.js RSC 载荷中的 plugins 数组），
  不抓取其它页面、不做高频轮询：用户主动启用功能后每次刷新抓取一次首页，
  网络失败时回退到上次成功的本地缓存。
- 静态资源按需缓存小图标（/icons/*.min.webp）与 README（/readmes/*.md）到本地，
  单个资源失败不影响其它资源；并发度限制为 4。
- 下载时优先测速，从最快的可用源下载；使用贵站的分块下载通道
  （/cipx-chunks/latest__{id}/manifest.json 与各 .part 分块，逐块校验 MD5）。
- 所有 HTTP 请求带可识别的 User-Agent：
  `IslandKit/1.0.0.0 (+https://github.com/owoflying/IslandKit)`
  便于贵方识别和统计。
- 我们的数据源仍以 ClassIsland 官方插件源为主，贵站作为额外插件源合并显示，
  官方源保留且优先；插件包版权归各插件作者所有。

## 遇到的问题与建议

1. **`/api/classisland/plugin/index.zip` 在部署站点返回 404**
   源码 `src/services/pluginIndex.ts` 里存在该路由，但静态导出（`out` 目录）部署后
   该路径不可用，页面实际是从官方
   `https://github.com/ClassIsland/PluginIndex/releases/download/latest/index.zip`
   拉取索引。因此客户端只能改为解析首页 RSC 载荷。若能提供稳定的公开索引 JSON 接口，
   对第三方客户端会更友好，也能避免依赖 HTML 内部结构。

2. **网站自述与数据上游**
   `/about` 页面把本站描述为 "official platform for ClassIsland users..."，
   而数据实际上来自官方 ClassIsland/PluginIndex 索引。
   为避免用户误以为是官方运营，建议在关于页补充数据来源与「非官方/社区镜像」说明。

3. **robots.txt 目前只有 content-signals 说明，没有 User-agent / Disallow 规则**
   我们已按「未禁止即可访问」处理，并主动设置 User-Agent、限制频率。
   若贵方对第三方程序化访问有偏好或限制，欢迎直接告知，我们会遵守并调整。

4. **官方下载源 `get.classisland.tech` 当前返回 500**
   （错误信息：InvalidAccessKeyId: Your account is disabled）
   这会导致 ClassIsland 内置插件源刷新失败。我们已实现多源合并与自动测速选源，
   在这种情况下会回退到 GitHub 直链与贵站分块通道，插件市场仍可用。

## 兼容性承诺

若贵方不希望第三方客户端以这种方式使用，或希望我们调整访问方式（例如改用指定 API、
降低请求频率、更换 User-Agent），请在本 issue 中说明，我们会及时修改并发布新版本。

谢谢！
```
