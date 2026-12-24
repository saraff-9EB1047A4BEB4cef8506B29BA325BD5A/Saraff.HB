import { useEffect, useState, type MouseEvent, type ReactNode } from 'react';
import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom';
import { Button, Drawer, Dropdown, Layout, Select, Tag } from 'antd';
import type { MenuProps } from 'antd';
import {
  BarChartOutlined,
  BankOutlined,
  DollarOutlined,
  FundOutlined,
  KeyOutlined,
  LogoutOutlined,
  MenuOutlined,
  ProfileOutlined,
  PieChartOutlined,
  RiseOutlined,
  SettingOutlined,
  UserOutlined,
  WalletOutlined,
} from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { useAuth } from '../auth/AuthContext';
import { useThemeMode, type ThemeMode } from './ThemeProvider';
import { LanguageSwitcher } from './LanguageSwitcher';
import { AppMark } from '../components/AppMark';
import { ChangePasswordModal } from './ChangePasswordModal';
import './AppLayout.css';

const desktopQuery = '(min-width: 992px)'; // Keep in sync with AppLayout.css.

export function AppLayout() {
  const { t } = useTranslation();
  const auth = useAuth();
  const navigate = useNavigate();
  const { resolved, mode, setMode } = useThemeMode();
  const [passwordOpen, setPasswordOpen] = useState(false);
  const [navigationOpen, setNavigationOpen] = useState(false);

  useEffect(() => {
    if (!window.matchMedia) return;
    const media = window.matchMedia(desktopQuery);
    const closeOnDesktop = (event: MediaQueryListEvent) => {
      if (event.matches) setNavigationOpen(false);
    };
    media.addEventListener?.('change', closeOnDesktop);
    return () => media.removeEventListener?.('change', closeOnDesktop);
  }, []);

  const health = useQuery({
    queryKey: ['health'],
    queryFn: api.health,
    staleTime: 300_000,
    retry: false,
  });

  const closeOnRouteSelection = (event: MouseEvent<HTMLAnchorElement>) => {
    if (!event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey) {
      setNavigationOpen(false);
    }
  };

  const routeLink = (path: string, icon: ReactNode, label: string) => (
    <li>
      <NavLink to={path} className="hb-shell-route" onClick={closeOnRouteSelection}>
        {icon}
        <span>{label}</span>
      </NavLink>
    </li>
  );

  const navigation = (
    <nav className="hb-shell-nav" aria-label={t('nav.navigation')}>
      {auth.tablespace && (
        <div className="hb-shell-workspace">
          <div className="hb-shell-nav-label">{t('auth.selectTablespace')}</div>
          <div className="hb-shell-workspace-name">{auth.tablespace}</div>
        </div>
      )}
      <div className="hb-shell-nav-group">
        <div className="hb-shell-nav-label">{t('nav.operations')}</div>
        <ul aria-label={t('nav.operations')}>
          {routeLink('/expenses', <WalletOutlined aria-hidden />, t('nav.expenses'))}
          {routeLink('/profits', <RiseOutlined aria-hidden />, t('nav.profits'))}
          {routeLink('/currency', <DollarOutlined aria-hidden />, t('nav.currency'))}
          {routeLink('/deposits', <FundOutlined aria-hidden />, t('nav.deposits'))}
          {routeLink('/liabilities', <ProfileOutlined aria-hidden />, t('nav.liabilities'))}
        </ul>
      </div>
      {auth.isRoot && (
        <div className="hb-shell-nav-group">
          <ul>{routeLink('/admin', <SettingOutlined aria-hidden />, t('nav.admin'))}</ul>
        </div>
      )}
      <div className="hb-shell-nav-group">
        <div className="hb-shell-nav-label">{t('nav.analytics')}</div>
        <ul aria-label={t('nav.analytics')}>
          {routeLink('/reports', <BarChartOutlined aria-hidden />, t('nav.reports'))}
          {routeLink('/olap', <PieChartOutlined aria-hidden />, t('nav.olap'))}
          {routeLink('/balances', <BankOutlined aria-hidden />, t('nav.balances'))}
        </ul>
      </div>
    </nav>
  );

  const userMenuItems: MenuProps['items'] = [
    { key: 'change-password', icon: <KeyOutlined />, label: t('auth.changePassword') },
    { type: 'divider' },
    { key: 'logout', icon: <LogoutOutlined />, label: t('auth.logout'), danger: true },
  ];

  const onUserMenuClick: MenuProps['onClick'] = ({ key }) => {
    if (key === 'change-password') setPasswordOpen(true);
    if (key === 'logout') {
      auth.logout();
      navigate('/login', { replace: true });
    }
  };

  const themeOptions: { value: ThemeMode; label: string }[] = [
    { value: 'system', label: t('theme.system') },
    { value: 'light', label: t('theme.light') },
    { value: 'dark', label: t('theme.dark') },
  ];

  return (
    <Layout hasSider className={`hb-layout hb-shell-${resolved}`}>
      <div className="hb-shell-rail">{navigation}</div>
      <Layout className="hb-shell-main">
        <header className="hb-shell-header">
          <div className="hb-shell-identity">
            <Link to="/" className="hb-shell-brand">
              <AppMark size={22} />
              <span>{t('app.title')}</span>
            </Link>
            <div className="hb-shell-mobile-trigger">
              <Button
                icon={<MenuOutlined aria-hidden />}
                aria-haspopup="dialog"
                aria-expanded={navigationOpen}
                onClick={() => setNavigationOpen(true)}
              >
                {t('nav.navigation')}
              </Button>
            </div>
            {health.data?.version && <Tag>{t('app.version', { version: health.data.version })}</Tag>}
          </div>
          <div className="hb-shell-tools">
            <div className="hb-shell-selects">
              <Select
                size="middle"
                aria-label={t('auth.selectTablespace')}
                value={auth.tablespace ?? undefined}
                onChange={(value) => {
                  auth.selectTablespace(value);
                  navigate('/');
                }}
                options={auth.tablespaces.map((item) => ({ value: item, label: item }))}
              />
              <LanguageSwitcher size="middle" />
              <Select<ThemeMode>
                size="middle"
                aria-label={t('theme.label')}
                value={mode}
                onChange={setMode}
                options={themeOptions}
              />
            </div>
            <Dropdown menu={{ items: userMenuItems, onClick: onUserMenuClick }} trigger={['click']}>
              <Button type="text" icon={<UserOutlined />}>
                {auth.userName}
              </Button>
            </Dropdown>
          </div>
        </header>
        <Layout.Content className="hb-content">
          <Outlet />
        </Layout.Content>
      </Layout>
      <Drawer
        rootClassName={`hb-shell-drawer hb-shell-${resolved}`}
        classNames={{ section: 'hb-shell-drawer-panel', body: 'hb-shell-drawer-body' }}
        title={t('nav.navigation')}
        placement="left"
        size="min(320px, 100vw)"
        open={navigationOpen}
        onClose={() => setNavigationOpen(false)}
        destroyOnHidden
      >
        {navigation}
      </Drawer>
      <ChangePasswordModal open={passwordOpen} onClose={() => setPasswordOpen(false)} />
    </Layout>
  );
}
