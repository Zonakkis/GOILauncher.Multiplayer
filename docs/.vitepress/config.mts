import { defineConfig } from 'vitepress'

// https://vitepress.dev/reference/site-config
export default defineConfig({
  // GitHub Pages 项目站点部署在 /<repo>/ 子路径下，必须与仓库名一致
  base: '/GOILauncher.Multiplayer/',
  lang: 'zh-CN',
  title: 'GOILauncher.Multiplayer',
  description: '跨平台的 Getting Over It 联机 Mod（支持 Windows、Android 与独立服务端）',
  // 排除内部给 Agent 参考的架构文档，避免被构建进公开文档站点
  srcExclude: ['agent/**'],
  lastUpdated: true,

  themeConfig: {
    // https://vitepress.dev/reference/default-theme-config
    outline: {
      level: [2, 3],
      label: '本页目录'
    },

    search: {
      provider: 'local',
      options: {
        translations: {
          button: {
            buttonText: '搜索文档',
            buttonAriaLabel: '搜索文档'
          },
          modal: {
            noResultsText: '无法找到相关结果',
            resetButtonTitle: '清除查询条件',
            footer: {
              selectText: '选择',
              navigateText: '切换',
              closeText: '关闭'
            }
          }
        }
      }
    },

    nav: [
      { text: '项目介绍', link: '/introduction/introduction', activeMatch: '^/introduction/' },
      { text: '安装教程', link: '/guide/windows', activeMatch: '^/guide/' },
      { text: '搭建服务器', link: '/server/overview', activeMatch: '^/server/' }
    ],

    sidebar: [
      {
        text: '介绍',
        items: [
          { text: '项目介绍', link: '/introduction/introduction' }
        ]
      },
      {
        text: '使用指南',
        items: [
          { text: 'Windows 安装', link: '/guide/windows' },
          { text: 'Android 安装', link: '/guide/android' },
          { text: '游戏内使用与操作', link: '/guide/gameplay' }
        ]
      },
      {
        text: '搭建服务器',
        items: [
          { text: '开服方式选择', link: '/server/overview' },
          { text: '独立服务端部署', link: '/server/dedicated-server' },
          { text: 'Web 监控面板与 API', link: '/server/web-ui' }
        ]
      }
    ],

    docFooter: {
      prev: '上一页',
      next: '下一页'
    },

    lastUpdated: {
      text: '最后更新于'
    },

    returnToTopLabel: '回到顶部',
    sidebarMenuLabel: '菜单',
    darkModeSwitchLabel: '主题',
    lightModeSwitchTitle: '切换到浅色模式',
    darkModeSwitchTitle: '切换到深色模式',

    socialLinks: [
      { icon: 'github', link: 'https://github.com/Zonakkis/GOILauncher.Multiplayer' }
    ]
  }
})
