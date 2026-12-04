import { afterNextRender, ChangeDetectionStrategy, Component, effect, ElementRef, inject, Injector, signal, untracked, viewChild, OnDestroy } from '@angular/core';
import { IdentityApiService } from '../identity/identity-api.service';
import { identityDateLabel } from '../identity/identity-presentation';
import { narrowOwnerCeiling, ownerCeilingKey, type OwnerCeilingChoice, type DelegationChallenge } from '../identity/delegation-client.model';
import { InstitutionalModalComponent } from '../ui/institutional-modal/institutional-modal.component';
import { InstitutionalStateComponent } from '../ui/institutional-system';

@Component({
  selector:'cs-owner-ceiling-editor',standalone:true,changeDetection:ChangeDetectionStrategy.OnPush,
  imports:[InstitutionalModalComponent,InstitutionalStateComponent],
  templateUrl:'./owner-ceiling-editor.component.html',styleUrl:'./delegation-editor.component.css',
  styles:[`
    /* Keep the exact scope readable; the initial step may scroll on small
       screens, but no sticky overlay covers the form or its primary action. */
    .owner-ceiling-review--selection { gap:var(--cs-space-3); }
    .owner-ceiling-scope { padding:var(--cs-space-3); align-self:start; }
    .owner-ceiling-scope p { margin:.25rem 0 .55rem; }
    .owner-ceiling-scope .delegation-exact { gap:var(--cs-space-2); }
    .owner-ceiling-review--selection .delegation-form { gap:var(--cs-space-2); }
    .owner-ceiling-review--selection .delegation-help { margin-top:0; }
    .owner-ceiling-duration { display:grid; gap:var(--cs-space-2); min-width:0; align-content:start; }
    .owner-ceiling-faculties { display:grid; gap:.5rem; min-width:0; margin:0; padding:.75rem; border:1px solid var(--cs-color-border); border-radius:var(--cs-radius-sm); }
    .owner-ceiling-faculties legend { padding-inline:.35rem; font-weight:650; font-size:var(--cs-text-sm); }
    .owner-ceiling-faculties label { display:flex; gap:.7rem; align-items:center; min-height:var(--cs-hit-target); font-size:var(--cs-text-sm); line-height:var(--cs-line-body); }
    .owner-ceiling-faculties input[type=checkbox] { flex:0 0 1.2rem; width:1.2rem; height:1.2rem; min-width:1.2rem; accent-color:var(--cs-color-action); }
    .owner-ceiling-faculties input:focus-visible { outline:3px solid var(--cs-color-focus); outline-offset:3px; }
    .owner-ceiling-faculties label:has(input:disabled) { color:var(--cs-color-muted); }
    [tabindex='-1']:focus-visible { outline:3px solid var(--cs-color-focus); outline-offset:3px; }
    .owner-ceiling-selection-error { margin:0; padding:.7rem .85rem; border:1px solid var(--cs-color-warning-border); border-radius:var(--cs-radius-sm); color:var(--cs-color-text-strong); background:var(--cs-color-warning-bg); font-size:var(--cs-text-sm); line-height:var(--cs-line-body); }
    .owner-ceiling-actions { display:grid; gap:inherit; min-width:0; }
    .owner-ceiling-mfa-summary { display:grid; gap:.25rem; }
    .owner-ceiling-mfa-summary p { margin:0; }
    .owner-ceiling-mfa-summary .owner-ceiling-terms { font-size:var(--cs-text-sm); line-height:1.35; color:var(--cs-color-text); }
    @media(min-width:720px) {
      .owner-ceiling-faculties { grid-template-columns:repeat(2,minmax(0,1fr)); gap:.25rem .65rem; }
      .owner-ceiling-faculties .delegation-help { grid-column:1 / -1; }
    }
    @media(min-width:900px) and (max-height:900px) {
      .owner-ceiling-review--selection { gap:var(--cs-space-2); }
      .owner-ceiling-scope .delegation-exact { grid-template-columns:repeat(3,minmax(0,1fr)); }
      .owner-ceiling-scope .delegation-exact > div { grid-template-columns:minmax(0,1fr); gap:.15rem; }
      .owner-ceiling-scope .delegation-exact dd { overflow-wrap:anywhere; }
      .owner-ceiling-review--selection .owner-ceiling-form--issue { grid-template-columns:minmax(0,1.15fr) minmax(0,.85fr); align-items:start; }
      .owner-ceiling-form--issue > .delegation-help,
      .owner-ceiling-form--issue > .owner-ceiling-actions { grid-column:1 / -1; }
      .owner-ceiling-faculties { grid-template-columns:minmax(0,1fr); }
    }
    @media(max-width:480px), (max-height:800px) {
      .owner-ceiling-mfa-summary { padding:.6rem .75rem; }
      .owner-ceiling-mfa { gap:.5rem; }
      .owner-ceiling-mfa .delegation-help { margin:0; line-height:1.4; }
    }
  `]
})
export class OwnerCeilingEditorComponent implements OnDestroy {
  private readonly identity=inject(IdentityApiService);
  private readonly injector=inject(Injector);
  private readonly review=viewChild<InstitutionalModalComponent>('review');
  private readonly heading=viewChild<ElementRef<HTMLElement>>('catalogHeading');
  private readonly selectionFeedback=viewChild<ElementRef<HTMLElement>>('selectionFeedback');
  private readonly selectionActions=viewChild<ElementRef<HTMLElement>>('selectionActions');
  readonly available=signal(false);
  readonly opened=signal(false);
  readonly status=signal<'idle'|'loading'|'ready'|'error'>('idle');
  readonly items=signal<readonly OwnerCeilingChoice[]>([]);
  readonly cursor=signal<string|null>(null);
  readonly selected=signal<OwnerCeilingChoice|null>(null);
  readonly intent=signal<OwnerCeilingChoice|null>(null);
  readonly challenge=signal<DelegationChallenge|null>(null);
  readonly busy=signal(false);
  readonly message=signal('');
  readonly modalError=signal('');
  // Local form errors do not pretend to be an asynchronous server receipt.
  readonly selectionError=signal('');
  readonly step=signal(1);
  readonly steps=['Revisar alcance','Confirmar con MFA'];
  readonly key=ownerCeilingKey;
  private generation=0;
  private expiryTimer:ReturnType<typeof setTimeout>|undefined;
  private refreshAfterClose=false;

  constructor(){
    effect(()=>{
      const state=this.identity.state();
      this.identity.delegationContext();
      untracked(()=>{
        this.reset();
        if(state==='authenticated')void this.probe();
      });
    });
  }
  ngOnDestroy():void{this.reset();}
  private current(g:number):boolean{
    return g===this.generation&&this.identity.state()==='authenticated';
  }
  private clearProof():void{
    if(this.expiryTimer!==undefined)clearTimeout(this.expiryTimer);
    this.expiryTimer=undefined;this.challenge.set(null);this.intent.set(null);
  }
  private clearSelection():void{
    this.clearProof();this.selected.set(null);this.step.set(1);this.modalError.set('');this.selectionError.set('');
  }
  private clearPage():void{this.items.set([]);this.cursor.set(null);}
  private reset():void{
    ++this.generation;this.refreshAfterClose=false;this.available.set(false);this.opened.set(false);
    this.clearPage();this.status.set('idle');this.message.set('');this.busy.set(false);this.clearSelection();
  }
  private async probe():Promise<void>{
    const g=this.generation;
    try{
      await this.identity.ownerCeilingCatalog();
      if(this.current(g))this.available.set(true);
    }catch{/* No authorized capability: no administration surface. */}
  }
  async toggle():Promise<void>{
    if(this.busy()||!this.available()||this.selected())return;
    if(this.opened()){
      ++this.generation;this.opened.set(false);this.clearPage();this.status.set('idle');
      this.message.set('');this.clearSelection();return;
    }
    this.opened.set(true);await this.load();
  }
  async load(next='start',focus=false):Promise<void>{
    if(!this.opened()||this.busy()||this.selected()||(next!=='start'&&next!==this.cursor()))return;
    const g=++this.generation;
    this.clearPage();this.status.set('loading');
    try{
      const page=await this.identity.ownerCeilingCatalog(next);
      if(this.current(g)){this.items.set(page.items);this.cursor.set(page.nextCursor);this.status.set('ready');}
    }catch{if(this.current(g))this.status.set('error');}
    finally{if(focus&&this.current(g))this.focusCatalog(g);}
  }
  choose(choice:OwnerCeilingChoice):void{
    if(this.busy()||this.status()!=='ready'||!this.items().includes(choice))return;
    const g=++this.generation;
    this.clearSelection();this.message.set('');this.selected.set(choice);
    afterNextRender(()=>{
      if(this.current(g)&&this.selected()===choice&&!this.busy())this.review()?.open();
    },{injector:this.injector});
  }
  dismiss():void{
    const refresh=this.refreshAfterClose,lostAction=this.status()==='error';
    this.refreshAfterClose=false;++this.generation;this.clearSelection();
    if(!this.opened()||this.identity.state()!=='authenticated')return;
    if(refresh)void this.load('start',true);
    else if(lostAction)this.focusCatalog(this.generation);
  }
  private focusCatalog(g:number):void{
    afterNextRender(()=>{
      if(this.current(g)&&this.opened())this.heading()?.nativeElement.focus();
    },{injector:this.injector});
  }
  date(value:string):string{return identityDateLabel(value,this.identity.profile()?.timeZone);}
  reference(value:string):string{return value.slice(0,8).toUpperCase()+'…'+value.slice(-8).toUpperCase();}
  flags(value:OwnerCeilingChoice):string{
    return value.mayAssign==='true'&&value.mayRevoke==='true'?'Conceder y revocar':
      value.mayAssign==='true'?'Solo conceder':value.mayRevoke==='true'?'Solo revocar':'Retiro definitivo';
  }
  clearSelectionError():void{this.selectionError.set('');}
  private explainInvalidSelection():void{
    const g=this.generation;
    this.selectionError.set('Selecciona al menos una facultad permitida y una vigencia disponible. Si el límite caducó, actualiza el catálogo.');
    afterNextRender(()=>{
      if(this.current(g)&&this.selected()&&this.step()===1&&this.selectionError()){
        this.selectionFeedback()?.nativeElement.focus();
        // Keep the focused alert and the next action together when the
        // modal viewport can contain both. Never scroll the underlying page.
        const actions=this.selectionActions()?.nativeElement;
        const content=actions?.closest<HTMLElement>('.cs-modal__content');
        if(actions&&content){
          const bounds=actions.getBoundingClientRect();
          const top=content.getBoundingClientRect().top+content.clientTop;
          const bottom=top+content.clientHeight;
          if(bounds.height<=content.clientHeight){
            const delta=bounds.bottom>bottom?bounds.bottom-bottom:bounds.top<top?bounds.top-top:0;
            if(delta)content.scrollTop+=delta;
          }
        }
      }
    },{injector:this.injector});
  }
  async prepare(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,choice=this.selected();
    if(!(form instanceof HTMLFormElement)||!choice||this.busy()||this.step()!==1||this.status()!=='ready'||!form.reportValidity())return;
    const fields=new FormData(form);
    let intent:OwnerCeilingChoice;
    try{
      intent=narrowOwnerCeiling(choice,fields.get('assign')==='on',fields.get('revoke')==='on',
        Number(fields.get('duration')??'5'));
    }catch{
      this.explainInvalidSelection();
      return;
    }
    this.selectionError.set('');
    const g=this.generation;this.busy.set(true);this.modalError.set('');
    try{
      const proof=await this.identity.ownerCeilingPrepare(intent);
      if(!this.current(g))return;
      this.intent.set(intent);this.challenge.set(proof);this.step.set(2);
      const deadline=Math.min(Date.parse(proof.expiresAtUtc),intent.command==='issue'?Date.parse(intent.expiresAtUtc):Infinity);
      this.expiryTimer=setTimeout(()=>{
        if(!this.current(g)||this.challenge()!==proof)return;
        this.clearProof();this.clearPage();this.status.set('error');
        this.modalError.set('La confirmación caducó. Cierra y actualiza los límites.');
      },Math.max(0,deadline-Date.now()));
    }catch{
      if(this.current(g)){
        this.clearProof();this.clearPage();this.status.set('error');this.selected.set(null);
        this.modalError.set('La acción ya no está disponible. Cierra y actualiza los límites.');
      }
    }finally{if(this.current(g))this.busy.set(false);}
  }
  async confirm(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,intent=this.intent(),proof=this.challenge();
    if(!(form instanceof HTMLFormElement)||!intent||!proof||this.busy()||!form.reportValidity())return;
    const code=String(new FormData(form).get('code')??'');
    form.reset();
    if(!/^[0-9]{6}$/.test(code)||Date.parse(proof.expiresAtUtc)<=Date.now()||
       (intent.command==='issue'&&Date.parse(intent.expiresAtUtc)<=Date.now())){
      this.clearProof();this.clearPage();this.status.set('error');
      this.modalError.set('La confirmación no es válida o caducó. Consulta de nuevo.');return;
    }
    const g=this.generation;
    this.busy.set(true);this.modalError.set('');this.clearProof();
    try{
      await this.identity.ownerCeilingConfirm(intent,proof.challenge,code);
      if(!this.current(g))return;
      this.clearPage();this.status.set('idle');this.selected.set(null);
      this.message.set(intent.command==='issue'?'Límite registrado por el servidor.':'Límite retirado por el servidor.');
      this.refreshAfterClose=true;this.busy.set(false);
      afterNextRender(()=>{
        if(this.current(g)&&this.refreshAfterClose)this.review()?.close();
      },{injector:this.injector});
    }catch{
      if(this.current(g)){
        this.clearPage();this.status.set('error');this.selected.set(null);
        this.modalError.set('No se pudo confirmar el resultado. Cierra y actualiza los límites antes de repetir la acción.');
      }
    }finally{if(this.current(g))this.busy.set(false);}
  }
}
