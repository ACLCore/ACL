---
title: 系统与业务管理
description: 站内信、通知、编码、菜单、工作流、插件入口。
outline: [2, 3]
---

# 系统与业务管理

## 站内信与通知

- **站内信** `/inbox`：收广播、审批、到期提醒；可读、下附件、标已读、写信。  
- **通知通道** `/notification-channels`（系统 → 系统设置）：配 SMTP / 企微 / 钉钉 / 飞书 / 短信，启停后立即生效。

## 系统设置

路径都在「系统 → 系统设置」：

| 页面 | 路径 | 作用 |
|---|---|---|
| **基础设置** | `/system/settings` | 企业与品牌标识、默认语言、日期格式、时区 |
| **编码规则** | `/view/CodeRule` | 自动编号 |
| **页面业务配置** | `/view/PageConfig` | 页开关与参数；也可点业务页右上角齿轮 |
| **全部附件** | `/view/SysAttachment` | 附件集中管理 |
| **系统菜单** | `/menu-builder` | 侧栏层级、排序、图标、显示名 |

## 数据模型

「系统 → 数据模型」：界面改模型与字段；**层级分类** `/view/Taxonomy` 供级联选择器。

## 工作流

| 页面 | 路径 |
|---|---|
| **流程定义** | `/entity/WorkflowDefinition` |
| **流程设计器** | `/workflow/designer` |
| **运行日志** | `/entity/WorkflowInstance` |
| **流程变量** | `/entity/WorkflowVariable` |

## 插件

- **插件列表** `/plugin-manager`：查看、启停（核心插件不能停；页面上传入口已关闭，仅通过受控发布流程部署）；插件重载后页面常整页刷新。  
- **插件日志** `/plugin-log`：加载与插件重载诊断。  
