import { QrCode } from '../../data/QrCode.tsx';
import { State } from '../State.tsx';

const ADDRESS = 'http://192.0.2.20:9317/';
export default function Scene() {
  return <div className="g-states"><State name="dark on white in every theme, with the address beside it"><QrCode text={ADDRESS} label={`Code for ${ADDRESS}`} /><p>{ADDRESS}</p></State></div>;
}

export function check(): string[] {
  const box = document.querySelector('.wl-qr-code svg')!.getBoundingClientRect(), colours = getComputedStyle(document.querySelector('.wl-qr-code')!);
  return [...(Math.abs(box.width - box.height) > 0.5 || box.width < 150 ? [`the code is ${box.width} by ${box.height}`] : []), ...(colours.backgroundColor === colours.color ? ['the code is not to be seen'] : [])];
}
