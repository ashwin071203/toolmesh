import { Eye, Plug, Sparkles, Waypoints, Zap } from 'lucide-react'
import type { ReactNode } from 'react'
import heroArt from '../assets/hero-mesh.svg'
import { BrandMark } from '../components/BrandMark'

const pillars = [
  { icon: <Plug size={18} aria-hidden="true" />, title: 'Connect', text: 'GitHub, Gmail, Slack, Notion and Drive behind one MCP gateway.' },
  { icon: <Waypoints size={18} aria-hidden="true" />, title: 'Understand', text: 'Permission-aware RAG with verifiable citations.' },
  { icon: <Zap size={18} aria-hidden="true" />, title: 'Execute', text: 'Bounded agents with approvals and safe recovery.' },
  { icon: <Eye size={18} aria-hidden="true" />, title: 'Observe', text: 'Every decision and tool call in the audit trail.' },
]

/** Signed-out entry point: product story on the left, authentication on the right. */
export function AuthLanding({ children }: { children: ReactNode }) {
  return (
    <div className="auth-landing">
      <section className="auth-story" aria-labelledby="landing-title">
        <BrandMark subtitle="AI integration platform" />
        <div className="auth-story-body">
          <span className="hero-tag">
            <Sparkles size={14} aria-hidden="true" /> Model Context Protocol gateway
          </span>
          <h1 id="landing-title">
            One connection.
            <br />
            Every business tool.
            <br />
            <em>Any AI assistant.</em>
          </h1>
          <p className="lede">
            ToolMesh is the controlled layer between AI assistants and your business apps. It
            connects your tools, grounds answers in your own knowledge, and asks a human before
            anything sensitive runs.
          </p>
          <img className="hero-art" src={heroArt} alt="ToolMesh hub connecting source control, email, chat, documents, drive and knowledge" />
          <div className="pillar-grid">
            {pillars.map((pillar) => (
              <div className="pillar" key={pillar.title}>
                {pillar.icon}
                <strong>{pillar.title}</strong>
                <span>{pillar.text}</span>
              </div>
            ))}
          </div>
        </div>
      </section>

      <aside className="auth-panel-wrap" aria-label="Sign in or create an account">
        <div>
          {children}
          <p className="auth-footnote">Running locally · your data stays on this machine</p>
        </div>
      </aside>
    </div>
  )
}
