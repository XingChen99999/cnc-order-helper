# 嘉立创 CNC 样品助手

Windows 桌面助手源码与 GitHub Releases 发布配置。

## 本地构建

在 Windows PowerShell 中运行：

```powershell
.\build.ps1
```

构建产物为 `dist\CncOrderHelper.exe`。需要 .NET Framework 4.x 编译器和 Windows UI Automation 程序集。

## 发布

推送形如 `v1.0.0` 的 Git 标签后，GitHub Actions 会构建 Windows 程序并创建 Release，供应用更新器下载。

## 使用范围

此程序在用户已打开的浏览器窗口中操作页面。请遵守网站活动规则；提交、地址选择和付款状态应在运行时检查。

## 自动更新

程序启动时会检查 `XingChen99999/cnc-order-helper` 的最新公开 Release，也可以点击窗口右上角的“检测更新并下载最新”手动检查。发现新版本时提示确认，下载后校验 Release 提供的 SHA-256 摘要，校验通过后替换程序并重新启动。推送 `v主版本.次版本.修订号` 标签即可构建对应版本。

## JLCSub SXR

仓库还包含没有源码的 `JLCSub.exe` 原始程序，以及 `JLCSub-SXR.exe` 自动更新启动器。启动器检查 `sxr-vX.Y.Z` Release，下载版本化程序并验证 SHA-256 后启动。下载包名为 `JLCSub-SXR-vX.Y.Z.zip`。详见 [`jlcsub/README.md`](jlcsub/README.md)。
