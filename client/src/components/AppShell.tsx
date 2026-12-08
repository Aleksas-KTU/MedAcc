import { Link, usePathname } from 'expo-router';
import React, { useState } from 'react';

import {
  ActionIcon,
  AdminIcon,
  CloseIcon,
  ConditionIcon,
  DashboardIcon,
  DrugIcon,
  LogoIcon,
  LogoutIcon,
  MenuIcon,
  TreatmentIcon,
} from '@/components/Icons';
import { useAuth } from '@/context/AuthContext';
import { API_BASE_URL } from '@/services/api';

interface NavItem {
  href: '/' | '/conditions' | '/treatments' | '/actions' | '/drugs' | '/admin';
  label: string;
  icon: React.ReactNode;
  adminOnly?: boolean;
}

const NAV_ITEMS: NavItem[] = [
  { href: '/', label: 'Dashboard', icon: <DashboardIcon /> },
  { href: '/conditions', label: 'Conditions', icon: <ConditionIcon /> },
  { href: '/treatments', label: 'Treatments', icon: <TreatmentIcon /> },
  { href: '/actions', label: 'Actions', icon: <ActionIcon /> },
  { href: '/drugs', label: 'Drugs', icon: <DrugIcon /> },
  { href: '/admin', label: 'Admin', icon: <AdminIcon />, adminOnly: true },
];

export function AppShell({ children }: { children: React.ReactNode }) {
  const { user, isLoading, hasRole, logout } = useAuth();
  const pathname = usePathname();
  const [mobileOpen, setMobileOpen] = useState(false);

  if (isLoading || !user) {
    return (
      <div className="app-shell">
        <main className="app-content">
          <div className="spinner-wrap">
            <div className="spinner" />
            <span>Loading session...</span>
          </div>
        </main>
      </div>
    );
  }

  const visibleNavItems = NAV_ITEMS.filter((item) => !item.adminOnly || hasRole('Admin'));
  const primaryRole = user.roles[0] ?? 'User';

  return (
    <div className="app-shell">
      <header className="app-header">
        <div className="app-header-inner">
          <Link href="/" className="brand-link">
            <LogoIcon size={26} />
            <span>MedAcc</span>
          </Link>

          <nav aria-label="Primary">
            <ul className="desktop-nav">
              {visibleNavItems.map((item) => {
                const isCurrent = pathname === item.href;
                return (
                  <li key={item.href}>
                    <Link
                      href={item.href}
                      className="header-nav-link"
                      aria-current={isCurrent ? 'page' : undefined}
                    >
                      {item.icon}
                      <span>{item.label}</span>
                    </Link>
                  </li>
                );
              })}
            </ul>
          </nav>

          <div className="header-user-area">
            <div className="header-user-chip">
              <span>{user.name}</span>
              <span className="header-role-tag">{primaryRole}</span>
            </div>

            <button
              type="button"
              className="header-logout-btn"
              onClick={() => void logout()}
            >
              <LogoutIcon />
              <span>Logout</span>
            </button>

            <button
              type="button"
              className="hamburger-btn"
              onClick={() => setMobileOpen((prev) => !prev)}
              aria-expanded={mobileOpen}
              aria-controls="mobile-nav-drawer"
              aria-label={mobileOpen ? 'Close navigation menu' : 'Open navigation menu'}
            >
              {mobileOpen ? <CloseIcon size={20} /> : <MenuIcon size={20} />}
            </button>
          </div>
        </div>

        <nav
          id="mobile-nav-drawer"
          aria-label="Mobile navigation"
          className={`mobile-nav ${mobileOpen ? 'is-open' : ''}`}
        >
          <div className="mobile-user-banner">
            <span>{user.name}</span>
            <span className="header-role-tag">{primaryRole}</span>
          </div>
          {visibleNavItems.map((item) => {
            const isCurrent = pathname === item.href;
            return (
              <Link
                key={item.href}
                href={item.href}
                className="header-nav-link"
                aria-current={isCurrent ? 'page' : undefined}
                onPress={() => setMobileOpen(false)}
              >
                {item.icon}
                <span>{item.label}</span>
              </Link>
            );
          })}
        </nav>
      </header>

      <main className="app-content">{children}</main>

      <footer className="app-footer">
        <div className="app-footer-inner">
          <div>
            <strong>MedAcc</strong> — Medical Treatment &amp; Accountability Tracker (KTU T120B165)
          </div>
          <div className="footer-links">
            <Link href="/" className="footer-link">
              Dashboard
            </Link>
            <Link href="/conditions" className="footer-link">
              Conditions
            </Link>
            <Link href="/treatments" className="footer-link">
              Treatments
            </Link>
            <Link href="/actions" className="footer-link">
              Actions
            </Link>
            <Link href="/drugs" className="footer-link">
              Drugs
            </Link>
            <a
              href={`${API_BASE_URL}/openapi/v1.json`}
              target="_blank"
              rel="noreferrer"
              className="footer-link"
            >
              OpenAPI Spec
            </a>
          </div>
        </div>
      </footer>
    </div>
  );
}
