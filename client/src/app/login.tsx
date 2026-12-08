import React, { useState } from 'react';

import { LogoIcon } from '@/components/Icons';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { ApiError } from '@/services/api';

export default function LoginScreen() {
  const { login, verify2fa, register } = useAuth();
  const { showToast } = useToast();

  const [tab, setTab] = useState<'login' | 'register'>('login');
  const [submitting, setSubmitting] = useState(false);

  // Login state
  const [loginUser, setLoginUser] = useState('');
  const [loginPass, setLoginPass] = useState('');
  const [twoFaToken, setTwoFaToken] = useState<string | null>(null);
  const [twoFaCode, setTwoFaCode] = useState('');

  // Register state
  const [regUser, setRegUser] = useState('');
  const [regName, setRegName] = useState('');
  const [regPass, setRegPass] = useState('');
  const [regRole, setRegRole] = useState<'Patient' | 'Buddy'>('Patient');
  const [regAge, setRegAge] = useState('35');

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      const challenge = await login(loginUser.trim(), loginPass);
      if (challenge) {
        setTwoFaToken(challenge.twoFactorToken);
        showToast('Enter the 6-digit code from your authenticator app.', 'info');
      }
    } catch (err) {
      const msg = err instanceof ApiError ? err.detail : 'Unable to sign in.';
      showToast(msg, 'error');
    } finally {
      setSubmitting(false);
    }
  };

  const handleVerify2fa = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!twoFaToken) return;
    setSubmitting(true);
    try {
      await verify2fa(twoFaToken, twoFaCode.trim());
    } catch (err) {
      const msg = err instanceof ApiError ? err.detail : 'Invalid 2FA code.';
      showToast(msg, 'error');
    } finally {
      setSubmitting(false);
    }
  };

  const handleRegister = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      await register({
        userName: regUser.trim(),
        name: regName.trim(),
        password: regPass,
        role: regRole,
        age: regRole === 'Patient' && regAge ? Number(regAge) : undefined,
      });
    } catch (err) {
      const msg = err instanceof ApiError ? err.detail : 'Registration failed.';
      showToast(msg, 'error');
    } finally {
      setSubmitting(false);
    }
  };

  const fillDemo = (userName: string) => {
    setTab('login');
    setTwoFaToken(null);
    setLoginUser(userName);
    setLoginPass('Password123!');
  };

  return (
    <div className="auth-page">
      <div className="auth-container">
        <div style={{ display: 'flex', flexDirection: 'column', justifyContent: 'space-between', gap: '1rem' }}>
          <div>
            <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.6rem', marginBottom: '0.75rem' }}>
              <LogoIcon size={32} />
              <span style={{ fontSize: '1.35rem', fontWeight: 700, color: '#0F766E' }}>MedAcc</span>
            </div>
            <h1 style={{ margin: '0 0 0.5rem', fontSize: '1.65rem', lineHeight: 1.2 }}>
              Medical Treatment &amp; Accountability Tracker
            </h1>
            <p className="page-subtitle" style={{ marginBottom: '1rem' }}>
              Track scheduled doses, verify photo proofs, and keep doctors and accountability buddies informed.
            </p>
            <img
              src="/medical-hero.svg"
              alt="Medication adherence checklist and medical shield illustration"
              className="responsive-img"
            />
          </div>

          <div className="notice-box">
            <div style={{ fontWeight: 700, marginBottom: '0.4rem' }}>Quick Demo Accounts (Password123!)</div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem' }}>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => fillDemo('dr.kazlauskas')}>
                Doctor
              </button>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => fillDemo('petras.jonaitis')}>
                Patient
              </button>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => fillDemo('ruta.jonaitiene')}>
                Buddy
              </button>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => fillDemo('admin')}>
                Admin
              </button>
            </div>
          </div>
        </div>

        <div>
          <div className="tabs-row" role="tablist" aria-label="Authentication mode">
            <button
              type="button"
              role="tab"
              aria-selected={tab === 'login'}
              className={`tab-btn ${tab === 'login' ? 'is-active' : ''}`}
              onClick={() => {
                setTab('login');
                setTwoFaToken(null);
              }}
            >
              Sign In
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={tab === 'register'}
              className={`tab-btn ${tab === 'register' ? 'is-active' : ''}`}
              onClick={() => {
                setTab('register');
                setTwoFaToken(null);
              }}
            >
              Register
            </button>
          </div>

          {tab === 'login' && !twoFaToken && (
            <form onSubmit={(e) => void handleLogin(e)} className="form-grid" aria-label="Sign in form">
              <div className="field">
                <label htmlFor="login-username">Username</label>
                <input
                  id="login-username"
                  name="username"
                  type="text"
                  className="input"
                  autoComplete="username"
                  autoCapitalize="none"
                  spellCheck={false}
                  value={loginUser}
                  onChange={(e) => setLoginUser(e.target.value)}
                  placeholder="e.g. dr.kazlauskas"
                  required
                />
              </div>

              <div className="field">
                <label htmlFor="login-password">Password</label>
                <input
                  id="login-password"
                  name="password"
                  type="password"
                  className="input"
                  autoComplete="current-password"
                  value={loginPass}
                  onChange={(e) => setLoginPass(e.target.value)}
                  required
                />
              </div>

              <button type="submit" className="btn btn-primary" disabled={submitting}>
                {submitting ? 'Signing in...' : 'Sign In'}
              </button>
            </form>
          )}

          {tab === 'login' && twoFaToken && (
            <form onSubmit={(e) => void handleVerify2fa(e)} className="form-grid" aria-label="2FA verification form">
              <p className="page-subtitle">
                Two-factor authentication is enabled. Enter the 6-digit code from your authenticator app.
              </p>
              <div className="field">
                <label htmlFor="twofa-code">6-Digit Code</label>
                <input
                  id="twofa-code"
                  name="code"
                  type="text"
                  inputMode="numeric"
                  pattern="\d{6}"
                  maxLength={6}
                  autoComplete="one-time-code"
                  className="input"
                  value={twoFaCode}
                  onChange={(e) => setTwoFaCode(e.target.value)}
                  placeholder="123456"
                  required
                />
              </div>
              <div style={{ display: 'flex', gap: '0.5rem' }}>
                <button
                  type="button"
                  className="btn btn-secondary"
                  onClick={() => {
                    setTwoFaToken(null);
                    setTwoFaCode('');
                  }}
                >
                  Back
                </button>
                <button type="submit" className="btn btn-primary" style={{ flex: 1 }} disabled={submitting}>
                  {submitting ? 'Verifying...' : 'Verify & Sign In'}
                </button>
              </div>
            </form>
          )}

          {tab === 'register' && (
            <form onSubmit={(e) => void handleRegister(e)} className="form-grid" aria-label="Register form">
              <div className="field">
                <label htmlFor="reg-username">Username</label>
                <input
                  id="reg-username"
                  name="username"
                  type="text"
                  className="input"
                  autoComplete="username"
                  autoCapitalize="none"
                  spellCheck={false}
                  minLength={3}
                  value={regUser}
                  onChange={(e) => setRegUser(e.target.value)}
                  required
                />
              </div>

              <div className="field">
                <label htmlFor="reg-name">Full Name</label>
                <input
                  id="reg-name"
                  name="name"
                  type="text"
                  className="input"
                  autoComplete="name"
                  minLength={2}
                  value={regName}
                  onChange={(e) => setRegName(e.target.value)}
                  required
                />
              </div>

              <div className="field">
                <label htmlFor="reg-password">Password (min 6 characters)</label>
                <input
                  id="reg-password"
                  name="password"
                  type="password"
                  className="input"
                  autoComplete="new-password"
                  minLength={6}
                  value={regPass}
                  onChange={(e) => setRegPass(e.target.value)}
                  required
                />
              </div>

              <fieldset className="fieldset-clean">
                <legend className="field-legend">Account Role</legend>
                <div className="radio-row">
                  <label className="field-inline">
                    <input
                      type="radio"
                      name="role"
                      value="Patient"
                      checked={regRole === 'Patient'}
                      onChange={() => setRegRole('Patient')}
                    />
                    <span>Patient</span>
                  </label>
                  <label className="field-inline">
                    <input
                      type="radio"
                      name="role"
                      value="Buddy"
                      checked={regRole === 'Buddy'}
                      onChange={() => setRegRole('Buddy')}
                    />
                    <span>Accountability Buddy</span>
                  </label>
                </div>
              </fieldset>

              {regRole === 'Patient' && (
                <div className="field">
                  <label htmlFor="reg-age">Age (optional)</label>
                  <input
                    id="reg-age"
                    name="age"
                    type="number"
                    min={0}
                    max={130}
                    className="input"
                    value={regAge}
                    onChange={(e) => setRegAge(e.target.value)}
                  />
                </div>
              )}

              <button type="submit" className="btn btn-primary" disabled={submitting}>
                {submitting ? 'Creating account...' : 'Create Account'}
              </button>
            </form>
          )}
        </div>
      </div>
    </div>
  );
}
