import { usePathname, useRouter } from 'expo-router';
import React, { createContext, useCallback, useContext, useEffect, useState } from 'react';

import { useToast } from '@/context/ToastContext';
import {
  api,
  clearTokens,
  getStoredAccessToken,
  getStoredRefreshToken,
  setOnSessionExpired,
} from '@/services/api';
import type {
  RegisterPayload,
  TwoFactorChallengeResponse,
  UserProfile,
  UserRole,
} from '@/types/api';

interface AuthContextValue {
  user: UserProfile | null;
  isLoading: boolean;
  isAuthenticated: boolean;
  hasRole: (role: UserRole) => boolean;
  login: (userName: string, password: string) => Promise<TwoFactorChallengeResponse | null>;
  verify2fa: (twoFactorToken: string, code: string) => Promise<void>;
  register: (payload: RegisterPayload) => Promise<void>;
  logout: () => Promise<void>;
  refreshUser: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const router = useRouter();
  const pathname = usePathname();
  const { showToast } = useToast();

  const refreshUser = useCallback(async () => {
    const hasToken = Boolean(getStoredAccessToken() || getStoredRefreshToken());
    if (!hasToken) {
      setUser(null);
      setIsLoading(false);
      return;
    }

    try {
      const profile = await api.getMe();
      setUser(profile);
    } catch {
      clearTokens();
      setUser(null);
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      void refreshUser();
    }, 0);
    return () => clearTimeout(timer);
  }, [refreshUser]);

  useEffect(() => {
    setOnSessionExpired(() => {
      setUser(null);
      showToast('Session expired. Please sign in again.', 'info');
      router.replace('/login');
    });
    return () => setOnSessionExpired(null);
  }, [router, showToast]);

  useEffect(() => {
    if (isLoading) return;
    const onLoginRoute = pathname === '/login';
    if (!user && !onLoginRoute) {
      router.replace('/login');
    } else if (user && onLoginRoute) {
      router.replace('/');
    }
  }, [isLoading, user, pathname, router]);

  const hasRole = useCallback(
    (role: UserRole) => Boolean(user?.roles.includes(role)),
    [user]
  );

  const login = useCallback(
    async (userName: string, password: string): Promise<TwoFactorChallengeResponse | null> => {
      const res = await api.login(userName, password);
      if ('requiresTwoFactor' in res && res.requiresTwoFactor) {
        return res;
      }
      if ('user' in res) {
        setUser(res.user);
        showToast(`Signed in as ${res.user.name}`, 'success');
        router.replace('/');
      }
      return null;
    },
    [router, showToast]
  );

  const verify2fa = useCallback(
    async (twoFactorToken: string, code: string) => {
      const res = await api.verify2fa(twoFactorToken, code);
      setUser(res.user);
      showToast(`Signed in as ${res.user.name}`, 'success');
      router.replace('/');
    },
    [router, showToast]
  );

  const register = useCallback(
    async (payload: RegisterPayload) => {
      const res = await api.register(payload);
      setUser(res.user);
      showToast(`Account created for ${res.user.name}`, 'success');
      router.replace('/');
    },
    [router, showToast]
  );

  const logout = useCallback(async () => {
    try {
      await api.logout();
    } finally {
      setUser(null);
      showToast('Signed out', 'info');
      router.replace('/login');
    }
  }, [router, showToast]);

  return (
    <AuthContext.Provider
      value={{
        user,
        isLoading,
        isAuthenticated: Boolean(user),
        hasRole,
        login,
        verify2fa,
        register,
        logout,
        refreshUser,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error('useAuth must be used within an AuthProvider');
  }
  return ctx;
}
