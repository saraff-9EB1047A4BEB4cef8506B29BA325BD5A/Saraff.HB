interface AppMarkProps {
  size?: number;
  className?: string;
}

export function AppMark({ size = 24, className }: AppMarkProps) {
  return (
    <svg
      viewBox="0 0 64 64"
      width={size}
      height={size}
      className={className}
      aria-hidden="true"
      focusable="false"
    >
      <defs>
        <linearGradient id="hb-mark-tile" x1="8" y1="4" x2="56" y2="62" gradientUnits="userSpaceOnUse">
          <stop stopColor="#1e4279" />
          <stop offset="1" stopColor="#0c1f3d" />
        </linearGradient>
        <linearGradient id="hb-mark-bead" x1="0" y1="0" x2="0" y2="1">
          <stop stopColor="#ffe08a" />
          <stop offset="0.55" stopColor="#f6b73c" />
          <stop offset="1" stopColor="#d98c12" />
        </linearGradient>
      </defs>
      <rect width="64" height="64" rx="14" fill="url(#hb-mark-tile)" />
      <rect
        x="2.5"
        y="2.5"
        width="59"
        height="59"
        rx="11.5"
        fill="none"
        stroke="#33598f"
        strokeOpacity=".55"
        strokeWidth="1.5"
      />
      <g stroke="#9db4d6" strokeWidth="1.6" strokeLinecap="round" opacity=".85">
        <path d="M11 22h42" />
        <path d="M11 32h42" />
        <path d="M11 42h42" />
      </g>
      <g fill="url(#hb-mark-bead)">
        <rect x="37.4" y="15.5" width="7.2" height="13" rx="3.6" />
        <rect x="45.2" y="15.5" width="7.2" height="13" rx="3.6" />
        <rect x="24.4" y="25.5" width="7.2" height="13" rx="3.6" />
        <rect x="32.2" y="25.5" width="7.2" height="13" rx="3.6" />
        <rect x="11.4" y="35.5" width="7.2" height="13" rx="3.6" />
        <rect x="19.2" y="35.5" width="7.2" height="13" rx="3.6" />
      </g>
    </svg>
  );
}
