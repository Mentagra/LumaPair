const shapes = {
  picker:'<path d="m11 6 7 7m-5-5 4-4a2.8 2.8 0 0 1 4 4l-4 4m-5-5-8 8-1 6 6-1 8-8M7 15h6"/>',
  github:'<path fill="currentColor" stroke="none" d="M12 .7a11.6 11.6 0 0 0-3.68 22.6c.58.1.79-.25.79-.56v-2.16c-3.22.7-3.9-1.37-3.9-1.37-.52-1.34-1.28-1.7-1.28-1.7-1.05-.72.08-.7.08-.7 1.16.08 1.77 1.19 1.77 1.19 1.03 1.77 2.71 1.26 3.37.96.1-.75.4-1.26.73-1.55-2.57-.3-5.28-1.29-5.28-5.73 0-1.27.45-2.3 1.19-3.11-.12-.29-.52-1.48.11-3.07 0 0 .97-.31 3.19 1.19a11.05 11.05 0 0 1 5.82 0c2.22-1.5 3.19-1.19 3.19-1.19.63 1.59.23 2.78.11 3.07.74.81 1.19 1.84 1.19 3.11 0 4.45-2.71 5.43-5.3 5.72.42.36.79 1.06.79 2.14v3.2c0 .31.21.67.8.56A11.6 11.6 0 0 0 12 .7Z"/>',
  download:'<path d="M12 3v12m-5-5 5 5 5-5M4 15v3a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-3"/>',
  windows:'<path fill="currentColor" stroke="none" d="M2 2h9v9H2zm11 0h9v9h-9zM2 13h9v9H2zm11 0h9v9h-9z"/>',
  right:'<path d="M4 12h16m-7-7 7 7-7 7"/>',
  up:'<path d="M12 20V4m-7 7 7-7 7 7"/>',
  laptop:'<rect x="4" y="4" width="16" height="13" rx="2"/><path d="M2 20h20"/>',
  hinge:'<path d="m4 10 16 6M3 19h18"/>',
  sun:'<circle cx="12" cy="12" r="4.6"/><path d="M12 1v2m0 18v2M1 12h2m18 0h2M4 4l1.5 1.5m13 13L20 20M4 20l1.5-1.5m13-13L20 4"/>',
  offline:'<path d="M2.5 2.5l19 19M2 9c1-.9 2.4-1.7 4-2.4M10 5.3C15 4.6 19 6.2 22 9m-17 4c1.3-1.2 3-2.1 5-2.4m6 .6c1 .4 2.1 1 3 1.8M8.5 16.5a5 5 0 0 1 7 0M12 20h.1"/>',
  privacy:'<path d="m12 2 8.5 3v6c0 6-5 10-8.5 11-3.5-1-8.5-5-8.5-11V5Z"/><path d="m8 12 3 3 5-6"/>',
  lang:'<circle cx="12" cy="12" r="10"/><ellipse cx="12" cy="12" rx="4.5" ry="10"/><path d="M2 12h20"/>',
  service:'<rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8m-4-4v4m-6-10h3l2-4 2 6 2-3h3"/>',
  screens:'<rect x="2" y="4" width="14" height="11" rx="2"/><path d="M9 19H6m3-4v4m10-10h1a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2h-6a2 2 0 0 1-2-2"/>',
  events:'<path d="M13.5 2 4 14h7l-.5 8L20 10h-7Z"/>',
  modes:'<rect x="1.5" y="5" width="21" height="14" rx="2"/><path d="M5 9h.1m3.4 0h.1m3.4 0h.1m3.4 0h.1m3.4 0h.1M5 12h.1m3.4 0h.1m3.4 0h.1m3.4 0h.1m3.4 0h.1M8 15h8"/>',
  settings:'<path d="M3 7h4m5 0h9M3 17h9m5 0h4"/><circle cx="9" cy="7" r="2.5"/><circle cx="15" cy="17" r="2.5"/>'
}
export function icon(name) {
  if (!shapes[name]) throw Error('Unknown icon')
  return `<svg aria-hidden="true" width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${shapes[name]}</svg>`
}
