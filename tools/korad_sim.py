"""Fake KORAD KA3005P on a pty. Prints the slave path, then serves forever. Load = 10 ohm resistor."""
import os, pty, select, sys, tty, time
master, slave = pty.openpty()
tty.setraw(slave)
print(os.ttyname(slave), flush=True)
st = dict(vset=5.0, iset=1.0, out=False, beep=True, ocp=False, ovp=False, mem={m:(m*3.3, 0.5*m) for m in range(1,6)})
R = 10.0
def outputs():
    if not st['out']: return 0.0, 0.0, True
    i = st['vset']/R
    if i > st['iset']: return st['iset']*R, st['iset'], False
    return st['vset'], i, True
def handle(cmd):
    c = cmd.strip()
    if c == '*IDN?': return b'KORAD KA3005P V5.8 SN:03379314'
    if c == 'VSET1?': return f"{st['vset']:05.2f}".encode()
    if c == 'ISET1?': return f"{st['iset']:.3f}".encode()
    v,i,cv = outputs()
    if c == 'VOUT1?': return f"{v:05.2f}".encode()
    if c == 'IOUT1?': return f"{i:.3f}".encode()
    if c == 'STATUS?': return bytes([(1 if cv else 0) | (0x10 if st['beep'] else 0) | (0x40 if st['out'] else 0)])
    if c.startswith('VSET1:'): st['vset']=float(c[6:]); return None
    if c.startswith('ISET1:'): st['iset']=float(c[6:]); return None
    if c in ('OUT1','OUT0'): st['out']= c=='OUT1'; return None
    if c in ('BEEP1','BEEP0'): st['beep']= c=='BEEP1'; return None
    if c[:3] in ('OCP','OVP'): st[c[:3].lower()] = c[3]=='1'; return None
    if c.startswith('RCL'): st['vset'],st['iset'] = st['mem'][int(c[3])]; return None
    if c.startswith('SAV'): st['mem'][int(c[3])] = (st['vset'],st['iset']); return None
    sys.stderr.write(f"unknown {c!r}\n"); return None
buf=b''
while True:
    r,_,_ = select.select([master],[],[],0.015)
    if r:
        buf += os.read(master, 256); continue
    if buf:
        cmd = buf.decode(errors='replace'); buf=b''
        sys.stderr.write(f"RX {cmd!r} -> "); rep = handle(cmd); sys.stderr.write(f"{rep!r}\n"); sys.stderr.flush()
        if rep: os.write(master, rep)
