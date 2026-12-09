import { writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { defineConfig, type HeadConfig, type PageData } from 'vitepress'
import { withMermaid } from 'vitepress-plugin-mermaid'

const base = normalizeBase(process.env.DOCS_BASE || '/')
const siteUrl = (process.env.DOCS_URL || '').replace(/\/$/, '')

export default withMermaid(defineConfig({
  lang: 'zh-CN',
  title: 'ACLPlugins',
  description: 'ACLPlugins 手册：操作手册讲登录、列表与授权；开发手册讲插件、元数据与 API。',
  base,
  cleanUrls: true,
  lastUpdated: true,
  titleTemplate: ':title · ACLPlugins',
  sitemap: siteUrl ? { hostname: siteUrl } : undefined,
  mermaid: {
    theme: 'base',
    themeVariables: {
      fontFamily: 'ui-sans-serif, system-ui, "PingFang SC", "Microsoft YaHei", sans-serif',
      fontSize: '14px',
      primaryColor: '#e7f0f6',
      primaryTextColor: '#16324a',
      primaryBorderColor: '#3d6f91',
      secondaryColor: '#f3f1ea',
      tertiaryColor: '#eef6ef',
      lineColor: '#5b6b7a',
      secondaryTextColor: '#16324a',
      tertiaryTextColor: '#16324a',
      mainBkg: '#e7f0f6',
      nodeBorder: '#3d6f91',
      clusterBkg: '#f7f8fa',
      clusterBorder: '#c5ced6',
      titleColor: '#16324a',
      edgeLabelBackground: '#ffffff'
    }
  },
  head: [
    ['meta', { name: 'robots', content: 'index,follow' }],
    ['meta', { property: 'og:type', content: 'website' }],
    ['meta', { property: 'og:locale', content: 'zh_CN' }],
    ['meta', { property: 'og:site_name', content: 'ACLPlugins' }],
    ['meta', { name: 'twitter:card', content: 'summary' }]
  ],
  themeConfig: {
    nav: [
      { text: '操作手册', link: '/manual/' },
      { text: '开发手册', link: '/guide/overview' }
    ],
    sidebar: {
      '/manual/': [
        {
          text: '操作手册',
          items: [
            { text: '1. 手册概览', link: '/manual/' },
            { text: '2. 登录与组织', link: '/manual/sign-in' },
            { text: '3. 列表与保存', link: '/manual/lists' },
            { text: '4. 角色与授权', link: '/manual/access' },
            { text: '5. 业务助手', link: '/manual/chat' },
            { text: '6. 系统与业务管理', link: '/manual/admin' }
          ]
        }
      ],
      '/guide/': [
        {
          text: '开发手册',
          items: [
            { text: '1. 框架简介', link: '/guide/overview' },
            { text: '2. 开发流程', link: '/guide/feature' },
            { text: '3. 运行原理', link: '/guide/runtime' },
            { text: '4. 架构', link: '/guide/architecture' },
            { text: '5. 插件', link: '/guide/plugin' },
            { text: '6. 实体', link: '/guide/entity' },
            { text: '7. PageView', link: '/guide/page' },
            { text: '8. 命令与弹窗', link: '/guide/commands' },
            { text: '9. 选择器与数据源', link: '/guide/lookup' },
            { text: '10. 数据访问', link: '/guide/data' },
            { text: '11. API', link: '/guide/api' },
            { text: '12. 权限与菜单', link: '/guide/security' },
            { text: '13. 平台内置能力', link: '/guide/platform' },
            { text: '14. 工作流与通知', link: '/guide/workflows' },
            { text: '15. 提示与多语言', link: '/guide/i18n-prompts' },
            { text: '16. 数据内核与架构约束', link: '/guide/conventions' },
            { text: '17. AI 能力', link: '/guide/ai' },
            { text: '18. 部署', link: '/guide/deploy' },
            { text: '19. 开发规范速查', link: '/guide/skills' }
          ]
        }
      ]
    },
    outline: { label: '目录', level: [2, 3] },
    docFooter: { prev: '上一页', next: '下一页' },
    sidebarMenuLabel: '目录',
    returnToTopLabel: '回到顶部',
    darkModeSwitchLabel: '外观',
    lightModeSwitchTitle: '切换到浅色',
    darkModeSwitchTitle: '切换到深色',
    lastUpdated: { text: '更新于' },
    search: {
      provider: 'local',
      options: {
        translations: {
          button: {
            buttonText: '搜索',
            buttonAriaLabel: '搜索'
          },
          modal: {
            noResultsText: '没有找到结果',
            resetButtonTitle: '清除',
            footer: {
              selectText: '选择',
              navigateText: '切换',
              closeText: '关闭'
            }
          }
        }
      }
    }
  },
  transformHead(context) {
    const head: HeadConfig[] = []
    const url = absoluteUrl(context.page)
    const headline = context.pageData.title || 'ACLPlugins'
    const description = context.pageData.description || context.description || ''
    if (url) {
      head.push(
        ['link', { rel: 'canonical', href: url }],
        ['meta', { property: 'og:url', content: url }],
        ['link', { rel: 'alternate', hreflang: 'zh-CN', href: url }]
      )
    }
    if (description) {
      head.push(
        ['meta', { property: 'og:description', content: description }],
        ['meta', { name: 'twitter:description', content: description }]
      )
    }
    head.push(
      ['meta', { property: 'og:title', content: context.title }],
      ['meta', { name: 'twitter:title', content: context.title }],
      ['script', { type: 'application/ld+json' }, jsonLd(context.page, context.pageData, url, headline, description)]
    )
    return head
  },
  buildEnd(siteConfig) {
    const sitemap = siteUrl
      ? `Sitemap: ${joinUrl(siteUrl, base, 'sitemap.xml')}\n`
      : ''
    writeFileSync(
      resolve(siteConfig.outDir, 'robots.txt'),
      `User-agent: *\nAllow: /\n${sitemap}`
    )
  }
}))

function normalizeBase(value: string): string {
  if (!value || value === '/') return '/'
  const withSlash = value.startsWith('/') ? value : `/${value}`
  return withSlash.endsWith('/') ? withSlash : `${withSlash}/`
}

function absoluteUrl(page: string): string | undefined {
  if (!siteUrl) return undefined
  return joinUrl(siteUrl, base, routePath(page))
}

function routePath(page: string): string {
  return page.replace(/\.md$/, '').replace(/(^|\/)index$/, '').replace(/\/$/, '')
}

function joinUrl(origin: string, siteBase: string, route: string): string {
  const prefix = siteBase === '/' ? '' : siteBase.replace(/\/$/, '')
  const path = `${prefix}/${route}`.replace(/\/+/g, '/')
  if (path === '/') return `${origin}/`
  return `${origin}${path}`
}

function jsonLd(page: string, pageData: PageData, url: string | undefined, headline: string, description: string): string {
  const updated = pageData.lastUpdated ? new Date(pageData.lastUpdated).toISOString() : undefined
  const isHome = routePath(page) === ''
  const data: Record<string, unknown> = isHome
    ? {
        '@context': 'https://schema.org',
        '@type': 'WebSite',
        name: 'ACLPlugins 技术手册',
        description,
        inLanguage: 'zh-CN',
        url
      }
    : {
        '@context': 'https://schema.org',
        '@type': 'TechArticle',
        headline,
        description,
        inLanguage: 'zh-CN',
        url,
        dateModified: updated
      }
  return JSON.stringify(data)
}
