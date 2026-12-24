import '../test/setup';
import { describe, expect, it } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { LanguageProvider, useLanguage } from './LanguageContext';
import { accountDomainKeys, accountKindKeys, operationKindKeys } from '../api/labels';
import { AccountDomain, AccountKind, OperationKind } from '../api/types';
import { LANGUAGE_STORAGE_KEY } from './language';

function Probe() {
  const { preference, language, setPreference } = useLanguage();
  const { t } = useTranslation();
  return (
    <div>
      <span data-testid="language">{language}</span>
      <span data-testid="preference">{preference}</span>
      <span data-testid="label">{t('nav.expenses')}</span>
      <span data-testid="enum">{t(accountKindKeys[AccountKind.Group])}</span>
      <span data-testid="domain">{t(accountDomainKeys[AccountDomain.Expense])}</span>
      <span data-testid="op">{t(operationKindKeys[OperationKind.Purchase])}</span>
      <button type="button" onClick={() => setPreference('en')}>
        to-en
      </button>
      <button type="button" onClick={() => setPreference('ru')}>
        to-ru
      </button>
    </div>
  );
}

function renderProbe() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <LanguageProvider>
        <Probe />
      </LanguageProvider>
    </QueryClientProvider>,
  );
}

describe('LanguageProvider', () => {
  it('switches language instantly and persists the preference', async () => {
    const user = userEvent.setup();
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'ru');
    renderProbe();

    expect(screen.getByTestId('label')).toHaveTextContent('Расходы');
    expect(screen.getByTestId('enum')).toHaveTextContent('Группа');
    expect(screen.getByTestId('domain')).toHaveTextContent('Расход');
    expect(screen.getByTestId('op')).toHaveTextContent('Покупка');

    await user.click(screen.getByText('to-en'));

    await waitFor(() => expect(screen.getByTestId('label')).toHaveTextContent('Expenses'));
    expect(screen.getByTestId('enum')).toHaveTextContent('Group');
    expect(screen.getByTestId('domain')).toHaveTextContent('Expense');
    expect(screen.getByTestId('op')).toHaveTextContent('Purchase');
    expect(screen.getByTestId('language')).toHaveTextContent('en');
    expect(screen.getByTestId('preference')).toHaveTextContent('en');
    expect(window.localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('en');
    expect(document.documentElement.lang).toBe('en');

    await user.click(screen.getByText('to-ru'));
    await waitFor(() => expect(screen.getByTestId('label')).toHaveTextContent('Расходы'));
    expect(window.localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('ru');
  });
});
