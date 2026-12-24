import { Select } from 'antd';
import type { SelectProps } from 'antd';
import { useTranslation } from 'react-i18next';
import { useLanguage } from '../i18n/LanguageContext';
import type { LanguagePreference } from '../i18n/language';

export function LanguageSwitcher({ width, size = 'small' }: { width?: number; size?: SelectProps['size'] }) {
  const { t } = useTranslation();
  const { preference, setPreference } = useLanguage();
  return (
    <Select<LanguagePreference>
      size={size}
      aria-label={t('language.label')}
      value={preference}
      onChange={setPreference}
      style={width === undefined ? undefined : { width }}
      options={[
        { value: 'system', label: t('language.system') },
        { value: 'ru', label: t('language.ru') },
        { value: 'en', label: t('language.en') },
      ]}
    />
  );
}
