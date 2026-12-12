# 嘉立创 CNC 样品助手

Windows 桌面助手源码与 GitHub Releases 发布配置。

## 本地构建

在 Windows PowerShell 中运行：

```powershell
nuget install .\packages.config -OutputDirectory .\packages -ConfigFile .\NuGet.Config -Framework net462 -NonInteractive
.\build.ps1
```

构建产物为 `dist\CncOrderHelper.exe`。构建会将更新器依赖嵌入这个 EXE。

## 发布

推送形如 `v1.0.0` 的 Git 标签后，GitHub Actions 会构建 Windows 程序，并发布只含 `CncOrderHelper.exe` 的更新 ZIP。

## 使用范围

此程序在用户已打开的浏览器窗口中操作页面。请遵守网站活动规则；提交、地址选择和付款状态应在运行时检查。

## 自动更新

程序启动时会检查 `XingChen99999/cnc-order-helper` 的最新公开 Release，也可以点击窗口右上角的“检测更新并下载最新”手动检查。更新使用 Onova 处理 GitHub Release ZIP：新版本先下载并解压到 `%LOCALAPPDATA%\Onova\CncOrderHelper`，再由独立更新器替换当前 EXE 并重新打开程序。用户拿到和运行的仍是单个 EXE；更新时会在 LocalAppData 暂存更新器和文件。Release ZIP 只包含 `CncOrderHelper.exe`。推送 `v主版本.次版本.修订号` 标签即可构建对应版本。

## JLCSub SXR

仓库还包含没有源码的 `JLCSub.exe` 原始程序，以及 `JLCSub-SXR.exe` 自动更新启动器。启动器检查 `sxr-vX.Y.Z` Release，下载版本化程序并验证 SHA-256 后启动。下载包名为 `JLCSub-SXR-vX.Y.Z.zip`。详见 [`jlcsub/README.md`](jlcsub/README.md)。
