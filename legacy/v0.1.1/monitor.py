import os, sys, time, ctypes
from ctypes import wintypes
from datetime import datetime
from PySide6.QtCore import Qt, QTimer, QObject, Signal, QThread, QPoint, QRect, QSettings, QPropertyAnimation, QEasingCurve, QLockFile, QStandardPaths
from PySide6.QtGui import QColor, QPainter, QPen, QBrush, QLinearGradient, QFont, QCursor, QIcon, QPixmap
from PySide6.QtWidgets import QApplication, QWidget, QVBoxLayout, QHBoxLayout, QLabel, QPushButton, QMenu, QSystemTrayIcon, QInputDialog
from quota import fetch

APP='Kesila Codex Monitor'; VERSION='0.1.1'

def rect_for(hwnd):
    r=wintypes.RECT()
    if hwnd and ctypes.windll.user32.GetWindowRect(hwnd, ctypes.byref(r)):
        return QRect(r.left,r.top,r.right-r.left,r.bottom-r.top)
    return None

def taskbar():
    u=ctypes.windll.user32
    u.FindWindowW.restype=wintypes.HWND; u.FindWindowExW.restype=wintypes.HWND
    u.FindWindowW.argtypes=[wintypes.LPCWSTR,wintypes.LPCWSTR]
    u.FindWindowExW.argtypes=[wintypes.HWND,wintypes.HWND,wintypes.LPCWSTR,wintypes.LPCWSTR]
    u.GetWindowRect.argtypes=[wintypes.HWND,ctypes.POINTER(wintypes.RECT)]
    h=u.FindWindowW('Shell_TrayWnd',None)
    return rect_for(h),rect_for(u.FindWindowExW(h,None,'TrayNotifyWnd',None)) if h else None

def keep_on_top(widget):
    # Reassert z-order without moving, resizing or activating the overlay.
    u=ctypes.windll.user32
    u.SetWindowPos.argtypes=[wintypes.HWND,wintypes.HWND,ctypes.c_int,ctypes.c_int,ctypes.c_int,ctypes.c_int,wintypes.UINT]
    u.SetWindowPos.restype=wintypes.BOOL
    return bool(u.SetWindowPos(int(widget.winId()),-1,0,0,0,0,0x0001|0x0002|0x0010))

def remaining_text(w):
    return '—' if w is None else f'{w.remaining:.0f}%'

def countdown(w):
    if w is None or w.reset is None: return 'Reset time unavailable'
    sec=max(0,int(w.reset-time.time())); d,sec=divmod(sec,86400); h,sec=divmod(sec,3600); m=sec//60
    return ('Reset due • refresh pending' if w.reset<=time.time() else f'Resets in {d}d {h}h {m}m' if d else f'Resets in {h}h {m}m')

class Worker(QThread):
    success=Signal(object); failure=Signal(str)
    def run(self):
        try: self.success.emit(fetch())
        except Exception as e: self.failure.emit(str(e))

class Glass(QWidget):
    def __init__(self, parent=None, compact=False):
        super().__init__(parent); self.compact=compact
        self.setWindowFlags(Qt.Tool|Qt.FramelessWindowHint|Qt.WindowStaysOnTopHint)
        self.setAttribute(Qt.WA_TranslucentBackground)
    def paintEvent(self,event):
        p=QPainter(self); p.setRenderHint(QPainter.Antialiasing)
        r=self.rect().adjusted(1,1,-1,-1); g=QLinearGradient(0,0,0,self.height())
        g.setColorAt(0,QColor(66,76,90,232 if self.compact else 244)); g.setColorAt(.48,QColor(30,39,51,235)); g.setColorAt(1,QColor(19,25,34,242))
        p.setBrush(g); p.setPen(QPen(QColor(220,239,255,100),1)); rad=12 if self.compact else 22
        p.drawRoundedRect(r,rad,rad)

class Bar(QWidget):
    def __init__(self, height=5):
        super().__init__(); self.setFixedHeight(height); self.value=None
    def paintEvent(self,e):
        p=QPainter(self); p.setRenderHint(QPainter.Antialiasing); p.setPen(Qt.NoPen)
        h=self.height(); p.setBrush(QColor(255,255,255,35)); p.drawRoundedRect(self.rect(),h/2,h/2)
        if self.value is None or self.value<=0: return
        c=QColor('#95e4d7' if self.value>25 else '#ffd293' if self.value>10 else '#ff929d')
        g=QLinearGradient(0,0,self.width(),0); g.setColorAt(0,c.darker(120)); g.setColorAt(1,c)
        p.setBrush(g); p.drawRoundedRect(QRect(0,0,max(1,round(self.width()*self.value/100)),h),h/2,h/2)
    def set_value(self,w): self.value=None if w is None else w.remaining; self.update()

class Compact(Glass):
    clicked=Signal(); menu_requested=Signal(QPoint)
    def __init__(self):
        super().__init__(compact=True); self.setAttribute(Qt.WA_ShowWithoutActivating); self.setFixedSize(164,36); self.setCursor(Qt.PointingHandCursor)
        outer=QHBoxLayout(self); outer.setContentsMargins(9,4,9,4); outer.setSpacing(7)
        mark=QLabel('◈'); mark.setStyleSheet('font-size: 19px; color: #d7f5ff;'); outer.addWidget(mark)
        stack=QVBoxLayout(); stack.setSpacing(2); self.rows={}
        for key in ('5H','7D'):
            r=QHBoxLayout(); r.setSpacing(5); name=QLabel(key); name.setFixedWidth(20); name.setStyleSheet('font-size: 10px; color: #d7e4ef;'); r.addWidget(name)
            bar=Bar(4); r.addWidget(bar,1); val=QLabel('—'); val.setAlignment(Qt.AlignRight|Qt.AlignVCenter); val.setFixedWidth(32); val.setStyleSheet('font-size: 10px; font-weight: 600;'); r.addWidget(val); stack.addLayout(r); self.rows[key]=(bar,val)
        outer.addLayout(stack,1)
        for child in self.findChildren(QWidget): child.setAttribute(Qt.WA_TransparentForMouseEvents)
    def mouseReleaseEvent(self,e):
        if e.button()==Qt.LeftButton: self.clicked.emit()
        elif e.button()==Qt.RightButton: self.menu_requested.emit(e.globalPosition().toPoint())
    def render_data(self,data):
        for key,(bar,label) in self.rows.items():
            w=data.get(key); bar.set_value(w); label.setText(remaining_text(w))

class Popup(Glass):
    refresh=Signal(); dismissed=Signal()
    def __init__(self):
        super().__init__(); self.setFixedWidth(332); self.setMinimumHeight(300)
        layout=QVBoxLayout(self); layout.setContentsMargins(20,18,20,17); layout.setSpacing(12)
        top=QHBoxLayout(); heading=QLabel('◈  Codex Monitor'); heading.setStyleSheet('font-size: 20px; font-weight: 650;'); top.addWidget(heading); top.addStretch(); close=QPushButton('×'); close.setFixedSize(30,30); close.clicked.connect(self.hide); top.addWidget(close); layout.addLayout(top)
        self.status=QLabel('Connecting to Codex…'); self.status.setStyleSheet('color: #b7cedb; font-size: 12px;'); self.status.setWordWrap(True); layout.addWidget(self.status)
        self.rows={}
        for key,title in [('5H','5-hour limit'),('7D','Weekly limit')]:
            line=QHBoxLayout(); name=QLabel(title); name.setStyleSheet('font-size: 14px; font-weight: 500;'); line.addWidget(name); line.addStretch(); value=QLabel('—'); value.setStyleSheet('font-size: 21px; font-weight: 650; color: #c8f1ef;'); line.addWidget(value); layout.addLayout(line)
            bar=Bar(8); layout.addWidget(bar); reset=QLabel('Reset time unavailable'); reset.setStyleSheet('font-size: 11px; color: #b7cedb;'); layout.addWidget(reset); self.rows[key]=(bar,value,reset)
        footer=QHBoxLayout(); self.updated=QLabel('Not updated yet'); self.updated.setStyleSheet('font-size: 11px; color: #b7cedb;'); footer.addWidget(self.updated,1); button=QPushButton('Refresh'); button.clicked.connect(self.refresh); footer.addWidget(button); layout.addLayout(footer)
        self.anim=QPropertyAnimation(self,b'windowOpacity',self); self.anim.setDuration(140); self.anim.setEasingCurve(QEasingCurve.OutCubic)
    def show_animated(self):
        self.anim.stop(); self.setWindowOpacity(0); self.show(); self.raise_(); self.activateWindow(); self.anim.setStartValue(0.0); self.anim.setEndValue(1.0); self.anim.start()
    def keyPressEvent(self,e):
        if e.key()==Qt.Key_Escape: self.hide()
        else: super().keyPressEvent(e)
    def render_data(self,data,status,updated):
        self.status.setText(status)
        self.updated.setText('Updated '+datetime.fromtimestamp(updated).strftime('%H:%M:%S') if updated else 'Not updated yet')
        for key,(bar,val,reset) in self.rows.items():
            w=data.get(key); bar.set_value(w); val.setText(remaining_text(w)); reset.setText(countdown(w))

class Controller(QObject):
    def __init__(self,app,demo=False):
        super().__init__(); self.app=app; self.demo=demo; self.settings=QSettings('Kesila','CodexMonitor'); self.data={}; self.updated=None; self.status='Connecting to Codex…'; self.worker=None; self.last_position=None; self.force_above='--above' in sys.argv
        self.widget=Compact(); self.popup=Popup(); self.widget.clicked.connect(self.toggle); self.widget.menu_requested.connect(self.menu); self.popup.refresh.connect(self.refresh)
        pix=QPixmap(64,64); pix.fill(Qt.transparent); p=QPainter(pix); p.setRenderHint(QPainter.Antialiasing); p.setBrush(QColor('#283847')); p.setPen(QPen(QColor('#a5e9e4'),3)); p.drawRoundedRect(5,5,54,54,16,16); p.setFont(QFont('Segoe UI',22)); p.setPen(QColor('#e1ffff')); p.drawText(pix.rect(),Qt.AlignCenter,'◈'); p.end()
        self.tray=QSystemTrayIcon(QIcon(pix),self); self.tray.setToolTip(APP); self.tray.activated.connect(lambda reason:self.toggle() if reason==QSystemTrayIcon.Trigger else None)
        self.tray_menu=self.make_menu(); self.tray.setContextMenu(self.tray_menu); self.tray.show()
        self.tick=QTimer(self); self.tick.timeout.connect(self.update_ui); self.tick.start(1000)
        self.poll=QTimer(self); self.poll.timeout.connect(self.refresh); self.poll.start(60000)
        self.widget.show(); self.update_ui(); self.refresh()
    def make_menu(self):
        m=QMenu(); m.addAction('Open / close details',self.toggle); m.addAction('Refresh',self.refresh); m.addAction('Adjust taskbar offset…',self.offset); m.addAction('Toggle above-taskbar mode',self.toggle_above); m.addSeparator(); m.addAction('Exit',self.quit); return m
    def menu(self,point): self.make_menu().exec(point)
    def offset(self):
        n,ok=QInputDialog.getInt(None,APP,'Distance from system tray (logical pixels):',self.settings.value('offset',8,int),0,1600,1)
        if ok: self.settings.setValue('offset',n); self.update_ui()
    def toggle_above(self): self.settings.setValue('above',not (self.force_above or self.settings.value('above',False,bool))); self.force_above=False; self.update_ui()
    def position(self):
        screen=self.app.primaryScreen(); geo=screen.geometry(); avail=screen.availableGeometry(); ratio=screen.devicePixelRatio()
        above=self.force_above or self.settings.value('above',False,bool)
        try: bar,tray=taskbar()
        except Exception as e:
            print('Taskbar detection failed:',repr(e),flush=True); bar=tray=None
        # Prefer Qt logical screen coordinates for fallback; only convert Win32
        # coordinates when the detected taskbar is within the primary screen.
        offset=self.settings.value('offset',8,int)
        x=geo.right()-220-self.widget.width()-offset
        y=avail.bottom()-self.widget.height()-7
        mode='above-taskbar fallback'
        if bar and bar.width()>bar.height():
            bx=round(bar.left()/ratio); by=round(bar.top()/ratio); bh=round(bar.height()/ratio)
            if tray and tray.width()>0:
                tx=round(tray.left()/ratio)
                if geo.left()<tx<=geo.right(): x=tx-self.widget.width()-offset
            proposed=by+(bh-self.widget.height())//2
            if not above and geo.top()<=proposed and proposed+self.widget.height()<=geo.bottom()+1:
                y=proposed; mode='taskbar'
            elif not above and avail.bottom()>=geo.bottom()-1 and by>=geo.bottom()-3:
                # Auto-hide taskbar: keep overlay just above the screen edge.
                y=geo.bottom()-self.widget.height()-48; mode='auto-hide fallback'
        x=max(geo.left()+4,min(x,geo.right()-self.widget.width()-4))
        y=max(geo.top()+4,min(y,geo.bottom()-self.widget.height()+1))
        self.widget.move(x,y)
        if not self.widget.isVisible(): self.widget.show()
        topmost=keep_on_top(self.widget)
        state=(x,y,mode,topmost,ratio)
        if state!=self.last_position:
            print(f'Widget position: {state}; screen={geo}; available={avail}; taskbar={bar}; tray={tray}',flush=True)
            self.last_position=state
        if self.popup.isVisible():
            self.place_popup(); keep_on_top(self.popup)
    def place_popup(self):
        a=self.widget.geometry(); g=self.app.primaryScreen().availableGeometry(); self.popup.adjustSize(); x=max(g.left()+8,min(a.right()-self.popup.width()+1,g.right()-self.popup.width()-8)); y=max(g.top()+8,min(a.top()-self.popup.height()-10,g.bottom()-self.popup.height()-8)); self.popup.move(x,y)
    def toggle(self):
        if self.popup.isVisible(): self.popup.hide()
        else: self.place_popup(); self.popup.show_animated()
    def refresh(self):
        if self.demo:
            from quota import Window
            self.data={'5H':Window(74,int(time.time())+8040),'7D':Window(38,int(time.time())+288000)}; self.updated=time.time(); self.status='DEMO • simulated values'; self.update_ui(); return
        if self.worker is not None: return
        self.worker=Worker(self); self.worker.success.connect(self.on_success); self.worker.failure.connect(self.on_failure); self.worker.finished.connect(self.worker.deleteLater); self.worker.finished.connect(self.worker_finished); self.worker.start()
    def worker_finished(self): self.worker=None
    def on_success(self,data): self.data=data; self.updated=time.time(); self.status='Connected • remaining quota'; self.update_ui()
    def on_failure(self,error): self.status=('STALE • ' if self.data else 'Offline • ')+error; self.update_ui()
    def update_ui(self):
        self.position(); self.widget.render_data(self.data); stale=self.status.startswith('STALE'); self.widget.setToolTip(self.status); self.widget.setWindowOpacity(.60 if stale else 1); self.popup.render_data(self.data,self.status,self.updated)
        self.tray.setToolTip(APP+' | '+self.status+' | '+ ' / '.join(k+' '+remaining_text(self.data.get(k)) for k in ('5H','7D')))
    def quit(self):
        self.poll.stop(); self.tick.stop()
        if self.worker and self.worker.isRunning(): self.worker.wait(27000)
        self.tray.hide(); self.app.quit()

def main():
    if os.name!='nt': raise SystemExit('This widget is designed for Windows 11.')
    app=QApplication(sys.argv); app.setQuitOnLastWindowClosed(False); app.setStyle('Fusion'); app.setFont(QFont('Segoe UI',10)); app.setStyleSheet('QLabel { color: #edf6ff; background: transparent; } QPushButton { background: rgba(255,255,255,20); border: 1px solid rgba(255,255,255,55); border-radius: 9px; padding: 5px 9px; color: #e9f4ff; } QPushButton:hover { background: rgba(255,255,255,45); }')
    lock=QLockFile(os.path.join(QStandardPaths.writableLocation(QStandardPaths.TempLocation),'kesila-codex-monitor.lock'))
    if not lock.tryLock(100):
        print('Another Kesila Codex Monitor instance is running (or the lock could not be acquired). Exit it from the tray first.',flush=True)
        return 1
    print(f'{APP} {VERSION}; demo={"--demo" in sys.argv}',flush=True)
    controller=Controller(app,'--demo' in sys.argv); return app.exec()

if __name__=='__main__': sys.exit(main())
