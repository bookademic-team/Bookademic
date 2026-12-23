import { theme as antdTheme } from 'antd';

// Graphite + teal palette (Final sprint UI refresh). Screens and texts stay the same;
// only antd tokens, the layout chrome, the logo and dark mode change.
export const BRAND = {
  graphite: '#1E2226',
  graphiteDeep: '#16191C',
  graphiteRaised: '#2C3237',
  teal: '#0F766E',
  tealBright: '#14B8A6',
  tealSoft: '#5EEAD4',
};

const shared = {
  fontFamily: "'Inter', system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif",
  borderRadius: 8,
  fontSize: 14,
};

const siderMenu = {
  darkItemBg: BRAND.graphite,
  darkSubMenuItemBg: BRAND.graphite,
  darkItemColor: '#A9B0B6',
  darkItemHoverColor: '#FFFFFF',
  darkItemHoverBg: 'rgba(255,255,255,0.06)',
  darkItemSelectedBg: BRAND.graphiteRaised,
  darkItemSelectedColor: '#FFFFFF',
  itemBorderRadius: 8,
  itemMarginInline: 8,
};

export function buildTheme(mode) {
  const dark = mode === 'dark';
  return {
    algorithm: dark ? antdTheme.darkAlgorithm : antdTheme.defaultAlgorithm,
    token: {
      ...shared,
      colorPrimary: dark ? '#0D9488' : BRAND.teal,
      colorLink: dark ? BRAND.tealSoft : BRAND.teal,
      colorInfo: dark ? '#0D9488' : BRAND.teal,
      colorBgLayout: dark ? '#121417' : '#F5F6F7',
      colorBgContainer: dark ? '#1A1D21' : '#FFFFFF',
      colorBorderSecondary: dark ? '#262A2F' : '#E9ECEE',
      colorText: dark ? '#E6E8EA' : '#1C2024',
      colorTextSecondary: dark ? '#A3AAB1' : '#59616A',
    },
    components: {
      Layout: {
        siderBg: dark ? '#0E1012' : BRAND.graphite,
        headerBg: dark ? '#1A1D21' : '#FFFFFF',
        bodyBg: dark ? '#121417' : '#F5F6F7',
        headerPadding: '0 24px',
      },
      Menu: dark ? { ...siderMenu, darkItemBg: '#0E1012', darkSubMenuItemBg: '#0E1012', darkItemSelectedBg: '#1F2428' } : siderMenu,
      Card: { borderRadiusLG: 12 },
      // On dark surfaces the primary teal is too dim for text, so selected tabs use the soft one.
      Tabs: dark ? { itemSelectedColor: BRAND.tealSoft, itemHoverColor: BRAND.tealSoft, inkBarColor: BRAND.tealBright } : {},
      Table: { headerBg: dark ? '#1F2327' : '#F7F8F9' },
    },
  };
}
