import { createContext, useContext, useEffect, useState } from 'react';
import { BrowserRouter, Link, Navigate, Route, Routes, useNavigate } from 'react-router-dom';
import { api, session } from './api.js';

const Auth = createContext(null);
const money = value => new Intl.NumberFormat('pt-BR', {style:'currency',currency:'BRL'}).format(value / 100);
const statusNames = {received:'Recebido',preparing:'Em preparo',ready:'Pronto',completed:'Concluído',cancelled:'Cancelado'};
const statusSteps = {received:['preparing','cancelled'],preparing:['ready','cancelled'],ready:['completed']};
const emptyProduct = {name:'',category:'',price:'',stock:'',version:0};

function Message({error, children}) { return children && <p className={`message ${error ? 'error' : ''}`} role={error ? 'alert' : 'status'}>{children}</p>; }
function useResource(path) {
  const [data,setData] = useState([]);
  const [error,setError] = useState('');
  const [loading,setLoading] = useState(true);
  async function refresh() {
    setError('');
    try { const result = await api(path); setData(result); }
    catch (e) { setError(e.message); }
    finally { setLoading(false); }
  }
  useEffect(() => { let active = true; api(path).then(result => {if (active) setData(result);}).catch(e => {if(active) setError(e.message);}).finally(() => {if(active) setLoading(false);}); return () => {active=false;}; },[path]);
  return {data,error,loading,refresh};
}
function Header() {
  const {user,refresh} = useContext(Auth);
  const [error,setError] = useState('');
  const navigate = useNavigate();
  async function logout() {
    try { await api('/auth/logout',{method:'POST'}); await refresh(); navigate('/'); }
    catch(e) {setError(e.message);}
  }
  return <><header><Link className="brand" to="/"><span className="brand-icon" aria-hidden="true">A↗</span>Atendimento<span className="brand-detail">& Pedidos</span></Link><nav aria-label="Navegação principal"><Link to="/">Catálogo</Link>{user ? <><Link to={user.role === 'store' ? '/store/dashboard' : '/user/dashboard'}>{user.role === 'store' ? 'Minha loja' : 'Meus pedidos'}</Link><span className="account-name">{user.name}</span><button className="quiet" onClick={logout}>Sair</button></> : <><Link to="/login">Entrar</Link><Link className="button small" to="/register">Criar conta</Link></>}</nav></header><Message error>{error}</Message></>;
}
function AuthForm({register=false}) {
  const {user,refresh} = useContext(Auth);
  const navigate=useNavigate();
  const [form,setForm]=useState({name:'',email:'',password:'',repeat:'',role:'user'});
  const [error,setError]=useState('');
  const [busy,setBusy]=useState(false);
  if(user) return <Navigate to={user.role==='store' ? '/store/dashboard' : '/user/dashboard'} replace/>;
  const change=e=>setForm({...form,[e.target.name]:e.target.value});
  async function submit(e) {
    e.preventDefault(); setError('');
    if(register && form.password!==form.repeat){setError('As senhas não coincidem.');return;}
    setBusy(true);
    try { await api(register ? '/auth/register' : '/auth/login',{method:'POST',body:form}); const account=await refresh(); navigate(account.role==='store' ? '/store/dashboard' : '/user/dashboard'); }
    catch(e){setError(e.message);}finally{setBusy(false);}
  }
  return <section className="auth card"><p className="eyebrow">{register?'COMECE POR AQUI':'BEM-VINDO DE VOLTA'}</p><h1>{register?'Criar conta':'Entrar na sua conta'}</h1><p className="muted">{register?'Cadastre-se como cliente ou gerencie o catálogo da sua loja.':'Acesse seu catálogo ou acompanhe seus pedidos.'}</p><form onSubmit={submit}>
    {register && <><label>Tipo de conta<select name="role" value={form.role} onChange={change}><option value="user">Cliente</option><option value="store">Loja</option></select></label><label>{form.role==='store'?'Nome da loja':'Seu nome'}<input name="name" autoComplete="name" required minLength="2" maxLength="100" value={form.name} onChange={change}/></label></>}
    <label>E-mail<input type="email" name="email" autoComplete="email" required maxLength="254" value={form.email} onChange={change}/></label><label>Senha<input type="password" name="password" autoComplete={register?'new-password':'current-password'} minLength={register?12:1} maxLength="128" required value={form.password} onChange={change}/></label>
    {register && <><small className="muted">Use de 12 a 128 caracteres. Não reutilize senhas de outros serviços.</small><label>Repita a senha<input type="password" name="repeat" autoComplete="new-password" required minLength="12" maxLength="128" value={form.repeat} onChange={change}/></label></>}
    <Message error>{error}</Message><button disabled={busy}>{busy?'Aguarde…':register?'Criar conta':'Entrar'}</button></form><p className="muted">{register?'Já tem conta?':'Ainda não tem conta?'} <Link to={register?'/login':'/register'}>{register?'Entrar':'Criar conta'}</Link></p></section>;
}
function Protected({role,children}) {
  const {user}=useContext(Auth);
  return !user ? <Navigate to="/login" replace/> : user.role!==role ? <Navigate to="/" replace/> : children;
}
function Catalog() {
  const {user}=useContext(Auth);
  const products=useResource('/products');
  const [store,setStore]=useState('');
  const [cart,setCart]=useState({});
  const [message,setMessage]=useState('');
  const [error,setError]=useState('');
  const [busy,setBusy]=useState(false);
  const stores=[...new Map(products.data.map(p=>[p.storeId,p.storeName])).entries()];
  const selected=products.data.filter(p=>!store||p.storeId===store);
  const cartItems=products.data.filter(p=>cart[p.id]).map(p=>({...p,quantity:cart[p.id]}));
  const total=cartItems.reduce((sum,p)=>sum+p.priceCents*p.quantity,0);
  function add(p) {
    setError('');setMessage('');
    if(cartItems.length && cartItems[0].storeId!==p.storeId){setError('Conclua ou limpe o carrinho antes de escolher outra loja.');return;}
    if((cart[p.id]||0)>=Math.min(p.stock,100)){setError('Quantidade máxima disponível atingida.');return;}
    setCart({...cart,[p.id]:(cart[p.id]||0)+1});
  }
  async function checkout(){
    setBusy(true);setError('');setMessage('');
    try { const order=await api('/orders',{method:'POST',body:{items:cartItems.map(p=>({productId:p.id,quantity:p.quantity}))}}); setCart({});setMessage(`Pedido ${order.id.slice(0,8)} recebido. Acompanhe em “Meus pedidos”.`);await products.refresh(); }
    catch(e){setError(e.message);await products.refresh();}finally{setBusy(false);}
  }
  return <><section className="hero"><p className="eyebrow">CATÁLOGO & GESTÃO DE PEDIDOS</p><h1>Da escolha ao pedido.<br/><span>Tudo no mesmo lugar.</span></h1><p className="muted">Consulte produtos, organize seu carrinho e acompanhe cada etapa do atendimento.</p><div className="project-note">Versão acadêmica local. Os pedidos são registrados neste sistema; não há pagamento nem envio por WhatsApp nesta versão.</div></section>
  <section><div className="section-head"><div><p className="eyebrow">EXPLORE</p><h2>Produtos disponíveis</h2></div><label className="store-filter">Loja<select value={store} onChange={e=>setStore(e.target.value)}><option value="">Todas as lojas</option>{stores.map(([id,name])=><option key={id} value={id}>{name}</option>)}</select></label></div><Message error>{products.error||error}</Message><Message>{message}</Message>{products.loading?<p>Carregando catálogo…</p>:!selected.length?<div className="empty card"><h3>O catálogo começa com a primeira loja.</h3><p className="muted">Crie uma conta de loja e adicione produtos para começar o fluxo local.</p>{!user&&<Link to="/register">Criar conta →</Link>}</div>:<div className="catalog-layout"><div className="product-grid">{selected.map(p=><article className="card product" key={p.id}><div className="product-symbol" aria-hidden="true">{p.category?p.category.slice(0,2).toUpperCase():'↗'}</div><p className="eyebrow">{p.storeName}</p><h3>{p.name}</h3><p className="muted">{p.category||'Geral'} · {p.stock} em estoque</p><strong className="price">{money(p.priceCents)}</strong>{user?.role==='user'?<button className="secondary" disabled={!p.stock||busy} onClick={()=>add(p)}>{p.stock?'Adicionar ao carrinho':'Esgotado'}</button>:!user?<Link to="/login">Entrar para pedir →</Link>:<small className="muted">Pedidos são feitos com uma conta de cliente.</small>}</article>)}</div>{user?.role==='user'&&<aside className="card cart"><h2>Seu carrinho</h2><p className="muted">Um pedido por loja.</p>{!cartItems.length?<p className="muted">Escolha um produto para começar.</p>:<>{cartItems.map(p=><div className="cart-row" key={p.id}><div><strong>{p.name}</strong><small>{p.quantity} × {money(p.priceCents)}</small></div><button className="quiet" aria-label={`Remover uma unidade de ${p.name}`} onClick={()=>setCart({...cart,[p.id]:cart[p.id]-1})}>−</button></div>)}<div className="cart-total"><span>Total</span><strong>{money(total)}</strong></div><button disabled={busy} onClick={checkout}>{busy?'Enviando…':'Confirmar pedido'}</button><button className="quiet" disabled={busy} onClick={()=>setCart({})}>Limpar carrinho</button></>}</aside>}</div>}</section></>;
}
function Orders({store=false}) {
  const resource=useResource('/orders');
  const [busy,setBusy]=useState('');
  const [error,setError]=useState('');
  async function update(order,status) {
    setError('');setBusy(order.id);
    try {await api(`/orders/${order.id}/status`,{method:'PATCH',body:{status,version:order.version}});await resource.refresh();}
    catch(e){setError(e.message);await resource.refresh();}finally{setBusy('');}
  }
  return <section className="orders"><div className="section-head"><h2>{store?'Pedidos da loja':'Meus pedidos'}</h2><button className="quiet" onClick={resource.refresh}>Atualizar</button></div><Message error>{resource.error||error}</Message>{resource.loading?<p>Carregando pedidos…</p>:!resource.data.length?<div className="card empty"><p className="muted">Nenhum pedido por aqui ainda.</p>{!store&&<Link to="/">Explorar catálogo →</Link>}</div>:<div className="order-list">{resource.data.map(o=><article className="card order" key={o.id}><div className="section-head"><div><p className="eyebrow">PEDIDO {o.id.slice(0,8)}</p><h3>{store?o.customerName:o.storeName}</h3></div><span className={`status ${o.status}`}>{statusNames[o.status]}</span></div><small className="muted">{new Date(o.createdAt).toLocaleString('pt-BR')}</small><ul>{o.items.map(i=><li key={i.productId}><span>{i.quantity} × {i.name}</span><span>{money(i.unitPriceCents*i.quantity)}</span></li>)}</ul><div className="cart-total"><span>Total registrado</span><strong>{money(o.totalCents)}</strong></div>{store&&<div className="actions">{(statusSteps[o.status]||[]).map(s=><button className={s==='cancelled'?'quiet danger':'secondary'} key={s} disabled={busy===o.id} onClick={()=>update(o,s)}>{s==='cancelled'?'Cancelar pedido':`Marcar como ${statusNames[s].toLowerCase()}`}</button>)}</div>}</article>)}</div>}</section>;
}
function StoreDashboard() {
  const products=useResource('/store/products');
  const [form,setForm]=useState(emptyProduct);
  const [editing,setEditing]=useState('');
  const [error,setError]=useState('');
  const [message,setMessage]=useState('');
  const [busy,setBusy]=useState(false);
  const change=e=>setForm({...form,[e.target.name]:e.target.value});
  async function save(e){
    e.preventDefault();setError('');setMessage('');setBusy(true);
    const body={name:form.name,category:form.category,priceCents:Math.round(Number(form.price)*100),stock:Number(form.stock),version:form.version};
    try{await api(`/store/products${editing?`/${editing}`:''}`,{method:editing?'PUT':'POST',body});setEditing('');setForm(emptyProduct);setMessage('Produto salvo.');await products.refresh();}
    catch(e){setError(e.message);}finally{setBusy(false);}
  }
  async function remove(p){
    if(!window.confirm(`Retirar “${p.name}” do catálogo? Pedidos anteriores serão preservados.`))return;
    setBusy(true);setError('');setMessage('');
    try{await api(`/store/products/${p.id}?version=${p.version}`,{method:'DELETE'});if(editing===p.id){setEditing('');setForm(emptyProduct);}await products.refresh();setMessage('Produto retirado do catálogo.');}
    catch(e){setError(e.message);}finally{setBusy(false);}
  }
  return <><div className="page-heading"><p className="eyebrow">PAINEL DA LOJA</p><h1>Seu catálogo, organizado.</h1><p className="muted">Gerencie produtos e acompanhe os pedidos recebidos.</p></div><section className="card"><div className="section-head"><h2>{editing?'Editar produto':'Adicionar produto'}</h2>{editing&&<button className="quiet" onClick={()=>{setEditing('');setForm(emptyProduct);}}>Cancelar edição</button>}</div><form className="product-form" onSubmit={save}><label>Nome<input name="name" minLength="2" maxLength="120" required value={form.name} onChange={change}/></label><label>Categoria<input name="category" maxLength="60" value={form.category} onChange={change}/></label><label>Preço (R$)<input name="price" type="number" min="0.01" max="100000" step="0.01" required value={form.price} onChange={change}/></label><label>Estoque<input name="stock" type="number" min="0" max="1000000" step="1" required value={form.stock} onChange={change}/></label><button disabled={busy}>{busy?'Salvando…':editing?'Salvar alterações':'Adicionar produto'}</button></form><Message error>{error||products.error}</Message><Message>{message}</Message><div className="table-wrap"><table><caption className="sr-only">Produtos ativos da sua loja</caption><thead><tr><th>Produto</th><th>Preço</th><th>Estoque</th><th>Ações</th></tr></thead><tbody>{products.data.map(p=><tr key={p.id}><td><strong>{p.name}</strong><small className="muted">{p.category||'Geral'}</small></td><td>{money(p.priceCents)}</td><td>{p.stock}</td><td className="actions"><button className="quiet" disabled={busy} onClick={()=>{setEditing(p.id);setForm({...p,price:(p.priceCents/100).toFixed(2)});setMessage('');}}>Editar</button><button className="quiet danger" disabled={busy} onClick={()=>remove(p)}>Retirar</button></td></tr>)}</tbody></table></div>{!products.loading&&!products.data.length&&<p className="muted">Você ainda não cadastrou produtos.</p>}</section><Orders store/></>;
}
function Shell(){
  return <><Header/><main id="conteudo"><Routes><Route path="/" element={<Catalog/>}/><Route path="/login" element={<AuthForm/>}/><Route path="/register" element={<AuthForm register/>}/><Route path="/store/dashboard" element={<Protected role="store"><StoreDashboard/></Protected>}/><Route path="/user/dashboard" element={<Protected role="user"><div className="page-heading"><p className="eyebrow">ÁREA DO CLIENTE</p><h1>Acompanhe cada etapa.</h1></div><Orders/></Protected>}/><Route path="*" element={<section className="card empty"><h1>Página não encontrada</h1><Link to="/">Voltar ao catálogo →</Link></section>}/></Routes></main><footer>Projeto acadêmico · React & ASP.NET Core<span>Catálogo, estoque e pedidos em banco local.</span></footer></>;
}
export default function App(){
  const [user,setUser]=useState(null),[loading,setLoading]=useState(true),[error,setError]=useState('');
  async function refresh(){const account=await session();setUser(account);return account;}
  useEffect(()=>{let active=true;session().then(account=>{if(active)setUser(account);}).catch(e=>{if(active)setError(e.message);}).finally(()=>{if(active)setLoading(false);});return()=>{active=false;};},[]);
  if(loading)return <main className="loading" role="status">Carregando atendimento…</main>;
  if(error)return <main className="auth card"><h1>Não foi possível conectar</h1><Message error>{error}</Message><button onClick={()=>window.location.reload()}>Tentar novamente</button></main>;
  return <Auth.Provider value={{user,refresh}}><BrowserRouter><a className="skip" href="#conteudo">Pular para o conteúdo</a><Shell/></BrowserRouter></Auth.Provider>;
}
