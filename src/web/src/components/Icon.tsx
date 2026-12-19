export function Icon({ name, size, className }: { name: string; size?: 'md'; className?: string }) {
  return (
    <svg className={[size ? 'wp-icon wp-icon--md' : 'wp-icon', className].filter(Boolean).join(' ')} aria-hidden="true">
      <use href={`#i-${name}`} />
    </svg>
  );
}
