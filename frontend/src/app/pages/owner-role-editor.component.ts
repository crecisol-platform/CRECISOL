import { afterNextRender, ChangeDetectionStrategy, Component, effect, ElementRef, inject, Injector, signal, untracked, viewChild, OnDestroy } from '@angular/core';
import { IdentityApiService } from '../identity/identity-api.service';
import { identityDateLabel } from '../identity/identity-presentation';
import { delegationRoleLabel, isCustomRoleCode, type OwnerRoleChoice, type DelegationChallenge } from '../identity/delegation-client.model';
import { InstitutionalModalComponent } from '../ui/institutional-modal/institutional-modal.component';
import { InstitutionalStateComponent } from '../ui/institutional-system';

@Component({
  selector:'cs-owner-role-editor',standalone:true,changeDetection:ChangeDetectionStrategy.OnPush,
  imports:[InstitutionalModalComponent,InstitutionalStateComponent],
  templateUrl:'./owner-role-editor.component.html',styleUrl:'./delegation-editor.component.css'
})
export class OwnerRoleEditorComponent implements OnDestroy {
  private readonly identity=inject(IdentityApiService);
  private readonly injector=inject(Injector);
  private readonly review=viewChild<InstitutionalModalComponent>('review');
  private readonly catalogHeading=viewChild<ElementRef<HTMLElement>>('roleCatalogHeading');
  readonly available=signal(false);
  readonly opened=signal(false);
  readonly status=signal<'idle'|'loading'|'ready'|'error'>('idle');
  readonly items=signal<readonly OwnerRoleChoice[]>([]);
  readonly customRoleCode=signal<string|null>(null);
  readonly selected=signal<OwnerRoleChoice|null>(null);
  readonly challenge=signal<DelegationChallenge|null>(null);
  readonly busy=signal(false);
  readonly message=signal('');
  readonly modalError=signal('');
  readonly step=signal(1);
  readonly roleLabel=delegationRoleLabel;
  readonly steps=['Revisar acción','Confirmar con MFA'];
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
    this.expiryTimer=undefined;this.challenge.set(null);
  }
  private clearSelection():void{
    this.clearProof();this.selected.set(null);this.step.set(1);this.modalError.set('');
  }
  private reset():void{
    ++this.generation;this.refreshAfterClose=false;this.available.set(false);this.opened.set(false);
    this.items.set([]);this.customRoleCode.set(null);this.status.set('idle');this.message.set('');this.busy.set(false);
    this.clearSelection();
  }
  private async probe():Promise<void>{
    const g=this.generation;
    try{
      await this.identity.ownerRoleCatalog();
      if(this.current(g))this.available.set(true);
    }catch{/* No authorized capability: no administration surface. */}
  }
  async toggle():Promise<void>{
    if(this.busy()||!this.available())return;
    if(this.opened()){
      ++this.generation;this.opened.set(false);this.items.set([]);this.customRoleCode.set(null);this.status.set('idle');
      this.message.set('');this.clearSelection();return;
    }
    this.opened.set(true);await this.load();
  }
  async consultCustomRole(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target;
    if(!(form instanceof HTMLFormElement)||!this.opened()||this.busy()||this.selected()||
       this.status()==='loading'||!form.reportValidity())return;
    const code='tenant-custom-'+String(new FormData(form).get('roleSlug')??'');
    if(!isCustomRoleCode(code))return;
    this.customRoleCode.set(code);this.message.set('');
    await this.load();
  }
  async showBuiltInRoles():Promise<void>{
    if(this.busy()||this.selected()||this.status()==='loading')return;
    this.customRoleCode.set(null);this.message.set('');
    await this.load();
  }
  async load():Promise<void>{
    if(!this.opened()||this.busy())return;
    const g=++this.generation;
    this.items.set([]);this.status.set('loading');
    try{
      const items=await this.identity.ownerRoleCatalog(this.customRoleCode()??undefined);
      if(this.current(g)){this.items.set(items);this.status.set('ready');}
    }catch{if(this.current(g))this.status.set('error');}
  }
  choose(choice:OwnerRoleChoice):void{
    if(this.busy()||this.status()!=='ready'||!this.items().includes(choice))return;
    const g=++this.generation;
    this.clearSelection();this.message.set('');this.selected.set(choice);
    afterNextRender(()=>{
      if(this.current(g)&&this.selected()===choice&&!this.busy())this.review()?.open();
    },{injector:this.injector});
  }
  dismiss():void{
    const refresh=this.refreshAfterClose, lostAction=this.status()==='error';
    this.refreshAfterClose=false;++this.generation;this.clearSelection();
    if(!this.opened()||this.identity.state()!=='authenticated')return;
    // The institutional modal normally restores the invoking button. A
    // committed transition or a denied stale catalog removes that button.
    // Move focus to a stable heading, never automatically retry a mutation.
    if(refresh)void this.refreshAndFocus();
    else if(lostAction)this.focusCatalog(this.generation);
  }
  private focusCatalog(g:number):void{
    afterNextRender(()=>{
      if(this.current(g)&&this.opened())this.catalogHeading()?.nativeElement.focus();
    },{injector:this.injector});
  }
  private async refreshAndFocus():Promise<void>{
    const g=this.generation+1;
    await this.load();
    if(this.current(g))this.focusCatalog(g);
  }
  date(value:string):string{return identityDateLabel(value,this.identity.profile()?.timeZone);}
  async prepare():Promise<void>{
    const choice=this.selected();
    if(!choice||this.busy()||this.step()!==1||this.status()!=='ready')return;
    const g=this.generation;this.busy.set(true);this.modalError.set('');
    try{
      const proof=await this.identity.ownerRolePrepare(choice);
      if(!this.current(g))return;
      this.challenge.set(proof);this.step.set(2);
      this.expiryTimer=setTimeout(()=>{
        if(!this.current(g)||this.challenge()!==proof)return;
        this.clearProof();this.items.set([]);this.status.set('error');
        this.modalError.set('La confirmación caducó. Cierra y actualiza el catálogo.');
      },Math.max(0,Date.parse(proof.expiresAtUtc)-Date.now()));
    }catch{
      if(this.current(g)){
        this.clearProof();this.items.set([]);this.status.set('error');this.selected.set(null);
        this.modalError.set('La acción ya no está disponible. Cierra y actualiza el catálogo.');
      }
    }finally{if(this.current(g))this.busy.set(false);}
  }
  async confirm(event:Event):Promise<void>{
    event.preventDefault();
    const form=event.target,choice=this.selected(),proof=this.challenge();
    if(!(form instanceof HTMLFormElement)||!choice||!proof||this.busy()||!form.reportValidity())return;
    const code=String(new FormData(form).get('code')??'');
    form.reset();
    if(!/^[0-9]{6}$/.test(code)||Date.parse(proof.expiresAtUtc)<=Date.now()){
      this.clearProof();this.items.set([]);this.status.set('error');
      this.modalError.set('La confirmación no es válida o caducó. Consulta de nuevo.');return;
    }
    const g=this.generation;
    this.busy.set(true);this.modalError.set('');this.clearProof();
    try{
      await this.identity.ownerRoleConfirm(choice,proof.challenge,code);
      if(!this.current(g))return;
      this.items.set([]);this.status.set('idle');this.selected.set(null);
      this.message.set(choice.command==='create'?'Rol registrado por el servidor.':'Retiro registrado por el servidor.');
      this.refreshAfterClose=true;this.busy.set(false);
      afterNextRender(()=>{
        if(this.current(g)&&this.refreshAfterClose)this.review()?.close();
      },{injector:this.injector});
    }catch{
      if(this.current(g)){
        this.items.set([]);this.status.set('error');this.selected.set(null);
        this.modalError.set('No se pudo confirmar el resultado. Cierra y actualiza el catálogo antes de repetir la acción.');
      }
    }finally{if(this.current(g))this.busy.set(false);}
  }
}
