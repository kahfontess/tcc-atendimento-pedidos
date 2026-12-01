"""HTTP integration checks against an isolated, temporary SQLite database."""
import concurrent.futures
from contextlib import closing
import http.cookiejar
import json
import os
from pathlib import Path
import socket
import sqlite3
import subprocess
import tempfile
import time
import unittest
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[1]
PASSWORD = 'Test-only-password-2026!'


class Client:
    def __init__(self, base):
        self.base = base
        self.cookies = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.cookies))
        self.csrf = None
        self.user = None
        self.session()

    def request(self, path, method='GET', body=None, csrf=True):
        headers = {'Content-Type': 'application/json'}
        if method != 'GET' and csrf:
            headers['X-CSRF-TOKEN'] = self.csrf or ''
        req = urllib.request.Request(self.base + '/api' + path,
                                     data=None if body is None else json.dumps(body).encode(),
                                     headers=headers, method=method)
        try:
            response = self.opener.open(req, timeout=30)
        except urllib.error.HTTPError as error:
            response = error
        raw = response.read()
        try:
            data = json.loads(raw) if raw else None
        except json.JSONDecodeError:
            data = raw.decode(errors='replace')
        return response.status, data

    def session(self):
        status, data = self.request('/session')
        if status != 200:
            raise RuntimeError(f'Session failed: {status}')
        self.csrf, self.user = data['csrfToken'], data['user']
        return self.user

    def register(self, role):
        email = f'{uuid.uuid4().hex}@example.test'
        status, result = self.request('/auth/register', 'POST', {
            'name': f'Conta {role}', 'email': email, 'password': PASSWORD, 'role': role
        })
        if status != 201:
            raise RuntimeError(f'Registration failed: {status}: {result}')
        self.session()
        return email


class ApiTests(unittest.TestCase):
    @classmethod
    def start_server(cls):
        env = os.environ.copy()
        env.update(ASPNETCORE_ENVIRONMENT='Development', DataDirectory=str(cls.data))
        dll = ROOT / 'server' / 'bin' / os.environ.get('APP_CONFIGURATION', 'Debug') / 'net8.0' / 'Atendimento.Api.dll'
        cls.log = open(cls.temp.name + '/server.log', 'ab')
        cls.process = subprocess.Popen(['dotnet', str(dll), '--urls', cls.base], cwd=ROOT / 'server',
                                       env=env, stdout=cls.log, stderr=subprocess.STDOUT,
                                       creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            if cls.process.poll() is not None:
                raise RuntimeError('Server exited. ' + Path(cls.temp.name + '/server.log').read_text(errors='replace')[-5000:])
            try:
                with urllib.request.urlopen(cls.base + '/api/health', timeout=1) as response:
                    if response.status == 200:
                        return
            except (OSError, urllib.error.URLError):
                time.sleep(.1)
        raise RuntimeError('API startup timeout')

    @classmethod
    def stop_server(cls):
        cls.process.terminate()
        cls.process.wait(timeout=15)
        cls.log.close()

    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='atendimento-test-')
        cls.data = Path(cls.temp.name) / 'data'
        with socket.socket() as sock:
            sock.bind(('127.0.0.1', 0))
            cls.base = f'http://127.0.0.1:{sock.getsockname()[1]}'
        cls.start_server()
        cls.store, cls.other_store, cls.customer, cls.other_customer = [Client(cls.base) for _ in range(4)]
        cls.store_email = cls.store.register('store')
        cls.other_store.register('store')
        cls.customer.register('user')
        cls.other_customer.register('user')

    @classmethod
    def tearDownClass(cls):
        cls.stop_server()
        cls.temp.cleanup()

    def product(self, stock=10, price=1299, store=None):
        store = store or self.store
        status, body = store.request('/store/products', 'POST', {'name': 'Produto de teste', 'category': 'Teste', 'priceCents': price, 'stock': stock})
        self.assertEqual(status, 201, body)
        return body['id']

    def product_data(self, product_id, store=None):
        status, data = (store or self.store).request('/store/products')
        self.assertEqual(status, 200)
        return next(p for p in data if p['id'] == product_id)

    def order(self, product_id, quantity=1, customer=None, **extras):
        return (customer or self.customer).request('/orders', 'POST', {'items': [{'productId': product_id, 'quantity': quantity}], **extras})

    def order_data(self, order_id, client=None):
        status, data = (client or self.store).request('/orders')
        self.assertEqual(status, 200)
        return next(o for o in data if o['id'] == order_id)

    def test_01_health_and_public_catalogue(self):
        anonymous = Client(self.base)
        status, result = anonymous.request('/health')
        self.assertEqual((status, result['whatsAppAvailable']), (200, False))
        self.assertEqual(anonymous.request('/products')[0], 200)
        self.assertEqual(anonymous.request('/store/products')[0], 401)
        self.assertEqual(anonymous.request('/orders')[0], 401)

    def test_02_registration_validation_and_duplicate(self):
        anonymous = Client(self.base)
        template = {'name':'Teste', 'email':'new@example.test', 'password':PASSWORD, 'role':'user'}
        for change in [{'role':'admin'}, {'email':'invalido'}, {'password':'123'}, {'name':'\nInvalid'}]:
            self.assertEqual(anonymous.request('/auth/register', 'POST', {**template, **change})[0], 400)
        self.assertEqual(anonymous.request('/auth/register', 'POST', {**template, 'email':self.store_email.upper()})[0], 409)

    def test_03_csrf_required_and_cookie_protection(self):
        anonymous = Client(self.base)
        self.assertEqual(anonymous.request('/auth/login','POST', {'email': self.store_email,'password':PASSWORD}, csrf=False)[0], 400)
        self.assertEqual(self.store.request('/store/products','POST', {'name':'CSRF product','priceCents':100,'stock':1}, csrf=False)[0], 400)
        session_cookie = next(c for c in self.store.cookies if c.name == 'atendimento.session')
        self.assertTrue(any(session_cookie.has_nonstandard_attr(name) for name in ('HttpOnly','httponly')))
        self.assertEqual((session_cookie.get_nonstandard_attr('SameSite') or session_cookie.get_nonstandard_attr('samesite')).lower(), 'strict')
        self.assertNotIn(PASSWORD, session_cookie.value)

    def test_04_real_login_and_logout(self):
        client = Client(self.base)
        self.assertEqual(client.request('/auth/login','POST', {'email':self.store_email,'password':'wrong'})[0], 401)
        self.assertEqual(client.request('/auth/login','POST', {'email':self.store_email,'password':PASSWORD})[0], 200)
        self.assertEqual(client.session()['role'], 'store')
        self.assertEqual(client.request('/auth/logout','POST',{})[0], 204)
        self.assertIsNone(client.session())
        self.assertEqual(client.request('/store/products')[0], 401)

    def test_05_role_and_store_isolation(self):
        pid = self.product()
        payload = {'name':'Changed', 'priceCents':500, 'stock':10, 'version':0}
        self.assertEqual(self.customer.request('/store/products','POST',payload)[0], 403)
        self.assertEqual(self.other_store.request('/store/products/'+pid,'PUT',payload)[0], 404)
        self.assertEqual(self.other_store.request('/store/products/'+pid+'?version=0','DELETE')[0], 404)
        self.assertEqual(self.store.request('/orders','POST',{'items':[{'productId':pid,'quantity':1}]})[0], 403)

    def test_06_product_validation_edit_and_conflict(self):
        template = {'name':'Produto', 'priceCents':100, 'stock':10}
        for change in [{'priceCents':0},{'stock':-1},{'stock':1.5},{'priceCents':10000001},{'name':''}]:
            self.assertEqual(self.store.request('/store/products','POST',{**template,**change})[0], 400)
        pid = self.product()
        self.assertEqual(self.store.request('/store/products/'+pid,'PUT',{**template,'version':0})[0], 204)
        self.assertEqual(self.product_data(pid)['priceCents'], 100)
        self.assertEqual(self.store.request('/store/products/'+pid,'PUT',{**template,'version':0})[0], 409)
        self.assertEqual(self.store.request('/store/products/'+pid+'?version=0','DELETE')[0], 409)

    def test_07_server_prices_and_stock(self):
        pid = self.product(stock=5, price=1299)
        status, order = self.order(pid, 2, totalCents=1, priceCents=1)
        self.assertEqual(status, 201, order)
        self.assertEqual(order['totalCents'], 2598)
        self.assertEqual(self.product_data(pid)['stock'], 3)
        stored = self.order_data(order['id'], self.customer)
        self.assertEqual(stored['items'][0]['unitPriceCents'], 1299)
        self.assertEqual(self.order(pid, 4)[0], 409)
        self.assertEqual(self.product_data(pid)['stock'], 3)

    def test_08_cart_validation_and_transaction_rollback(self):
        pid, other = self.product(stock=4), self.product(stock=0)
        for items in [[], [{'productId':pid,'quantity':0}], [{'productId':pid,'quantity':1},{'productId':pid,'quantity':1}]]:
            self.assertEqual(self.customer.request('/orders','POST',{'items':items})[0], 400)
        status, _ = self.customer.request('/orders','POST',{'items':[{'productId':pid,'quantity':1},{'productId':other,'quantity':1}]})
        self.assertEqual(status,409)
        self.assertEqual(self.product_data(pid)['stock'],4)
        cross_store = self.product(store=self.other_store)
        self.assertEqual(self.customer.request('/orders','POST',{'items':[{'productId':pid,'quantity':1},{'productId':cross_store,'quantity':1}]})[0],400)

    def test_09_concurrent_checkout_cannot_oversell(self):
        pid = self.product(stock=1)
        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as executor:
            results=list(executor.map(lambda customer:self.order(pid, customer=customer)[0],[self.customer,self.other_customer]))
        self.assertEqual(sorted(results), [201,409])
        self.assertEqual(self.product_data(pid)['stock'],0)

    def test_10_order_visibility_and_status_authorization(self):
        pid = self.product()
        _, created = self.order(pid)
        oid = created['id']
        self.assertNotIn(oid, [o['id'] for o in self.other_customer.request('/orders')[1]])
        self.assertNotIn(oid, [o['id'] for o in self.other_store.request('/orders')[1]])
        self.assertEqual(self.customer.request(f'/orders/{oid}/status','PATCH',{'status':'preparing','version':0})[0],403)
        self.assertEqual(self.other_store.request(f'/orders/{oid}/status','PATCH',{'status':'preparing','version':0})[0],404)
        self.assertEqual(self.store.request(f'/orders/{oid}/status','PATCH',{'status':'completed','version':0})[0],400)
        for version, status in enumerate(['preparing','ready','completed']):
            self.assertEqual(self.store.request(f'/orders/{oid}/status','PATCH',{'status':status,'version':version})[0],204)
        self.assertEqual(self.order_data(oid)['status'],'completed')
        self.assertEqual(self.store.request(f'/orders/{oid}/status','PATCH',{'status':'cancelled','version':3})[0],400)

    def test_11_cancellation_restocks_once(self):
        pid = self.product(stock=5)
        _, created = self.order(pid, 2)
        path = f"/orders/{created['id']}/status"
        self.assertEqual(self.store.request(path,'PATCH',{'status':'cancelled','version':0})[0],204)
        self.assertEqual(self.product_data(pid)['stock'],5)
        self.assertEqual(self.store.request(path,'PATCH',{'status':'cancelled','version':0})[0],409)
        self.assertEqual(self.store.request(path,'PATCH',{'status':'cancelled','version':1})[0],400)
        self.assertEqual(self.product_data(pid)['stock'],5)

    def test_12_removing_product_keeps_order_snapshot(self):
        pid = self.product(price=350)
        _, created = self.order(pid)
        self.assertEqual(self.store.request(f'/store/products/{pid}?version=1','DELETE')[0],204)
        self.assertNotIn(pid, [p['id'] for p in self.customer.request('/products')[1]])
        self.assertEqual(self.order(pid)[0],400)
        self.assertEqual(self.order_data(created['id'])['items'][0]['unitPriceCents'],350)
        self.assertEqual(self.store.request(f"/orders/{created['id']}/status",'PATCH',{'status':'cancelled','version':0})[0],204)

    def test_13_passwords_are_hashed_and_not_in_responses(self):
        with closing(sqlite3.connect(self.data/'atendimento.db')) as db:
            hashes = [row[0] for row in db.execute('SELECT PasswordHash FROM Accounts')]
        self.assertEqual(len(hashes),4)
        self.assertEqual(len(set(hashes)),4)
        self.assertTrue(all(PASSWORD not in value and len(value)>60 for value in hashes))
        self.assertNotIn('password',json.dumps(self.store.request('/session')[1]).lower())

    def test_99_persistence_after_restart(self):
        pid = self.product(stock=7,price=777)
        self.stop_server()
        self.start_server()
        self.assertEqual(self.product_data(pid)['stock'],7)
        self.assertEqual(self.store.session()['email'],self.store_email)


if __name__ == '__main__':
    unittest.main(verbosity=2)
