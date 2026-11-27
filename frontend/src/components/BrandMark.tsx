import { NavLink } from 'react-router-dom'

export function BrandGlyph() {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true">
      <path d="M12 2.5 20.2 7.25v9.5L12 21.5l-8.2-4.75v-9.5z" fill="#0b0b0c" />
      <path d="M8 10h8M12 10v6" stroke="#ffd60a" strokeWidth="2.4" strokeLinecap="round" />
      <circle cx="8" cy="10" r="1.8" fill="#ffd60a" />
      <circle cx="16" cy="10" r="1.8" fill="#ffd60a" />
      <circle cx="12" cy="16" r="1.8" fill="#ffd60a" />
    </svg>
  )
}

export function BrandMark({ to = '/', subtitle }: { to?: string; subtitle?: string }) {
  return (
    <NavLink className="brand" to={to} aria-label="ToolMesh home">
      <span className="brand-mark">
        <BrandGlyph />
      </span>
      <span>
        ToolMesh
        {subtitle ? <small>{subtitle}</small> : null}
      </span>
    </NavLink>
  )
}
