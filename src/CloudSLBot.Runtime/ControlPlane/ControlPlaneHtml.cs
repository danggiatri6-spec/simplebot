namespace CloudSLBot.Runtime.ControlPlane;

internal static class ControlPlaneHtml
{
    public const string DashboardPage = """
<!DOCTYPE html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8" />
  <title>Cloud SLBot — 本地 / 云端双端控制台</title>
  <style>
    * { box-sizing: border-box; }
    body { font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif; max-width: 1120px; margin: 24px auto; padding: 0 16px; background: #0f172a; color: #e2e8f0; }
    .card { background: #1e293b; border: 1px solid #334155; border-radius: 10px; padding: 18px; margin-bottom: 16px; }
    h1 { font-size: 20px; margin: 0 0 6px; }
    h2 { font-size: 16px; margin: 0 0 12px; }
    p.note { color: #94a3b8; font-size: 13px; margin: 0 0 12px; }
    .row { display: flex; gap: 12px; flex-wrap: wrap; }
    .col { flex: 1; min-width: 220px; }
    label { display: block; font-size: 12px; color: #cbd5e1; margin-bottom: 4px; }
    input, select { width: 100%; padding: 8px 10px; border-radius: 6px; border: 1px solid #475569; background: #0f172a; color: #f8fafc; font-size: 13px; }
    button { padding: 8px 14px; border: none; border-radius: 6px; font-size: 13px; font-weight: 600; cursor: pointer; }
    button.primary { background: #2563eb; color: #fff; }
    button.success { background: #16a34a; color: #fff; }
    button.danger { background: #dc2626; color: #fff; }
    button.ghost { background: #334155; color: #e2e8f0; }
    table { width: 100%; border-collapse: collapse; font-size: 13px; margin-top: 8px; }
    th, td { text-align: left; padding: 8px 10px; border-bottom: 1px solid #334155; }
    th { color: #94a3b8; font-weight: 600; }
    .badge { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 12px; font-weight: 600; }
    .badge.on { background: #14532d; color: #86efac; }
    .badge.off { background: #334155; color: #cbd5e1; }
    .badge.warn { background: #78350f; color: #fde68a; }
    .badge.err { background: #7f1d1d; color: #fca5a5; }
    pre { background: #020617; border: 1px solid #1e293b; border-radius: 8px; padding: 10px; height: 240px; overflow-y: auto; font-size: 12px; line-height: 1.45; white-space: pre-wrap; color: #cbd5e1; margin: 8px 0 0; }
    #msg { margin-top: 10px; font-size: 13px; min-height: 18px; }
  </style>
</head>
<body>
  <div class="card">
    <h1>Cloud SLBot — 电脑本地 / 云端自动协同控制台</h1>
    <p class="note">勾选每个账号的运行位置（本地 / 云端 / 停用），点击「应用并同步」后会自动先停旧端、再启新端，防止同一账号双端同时登录。</p>
    <div class="row" style="align-items:flex-end;">
      <div class="col" style="flex:2;">
        <label for="cloudUrl">云端 Agent 地址（例如 http://你的云端IP:18080，留空则仅本地运行）</label>
        <input id="cloudUrl" placeholder="http://1.2.3.4:18080" />
      </div>
      <div>
        <button class="ghost" onclick="saveCloudUrl()">连接 / 保存云端地址</button>
      </div>
      <div style="padding-bottom:6px;">
        云端连接：<span id="cloudConnBadge" class="badge off">未配置</span>
      </div>
    </div>
  </div>

  <div class="card">
    <h2>添加账号（密码自动保存在本地 <code>secrets/.env</code>，不写入 <code>accounts.json</code> 或 Git）</h2>
    <div class="row">
      <div class="col"><label>Account ID (留空将自动生成)</label><input id="newId" placeholder="例如: bot01" /></div>
      <div class="col"><label>First Name</label><input id="newFirst" placeholder="FirstName" /></div>
      <div class="col"><label>Last Name</label><input id="newLast" value="Resident" /></div>
      <div class="col"><label>Password</label><input id="newPass" type="password" autocomplete="off" /></div>
      <div class="col"><label>默认运行位置</label>
        <select id="newTarget">
          <option value="local">电脑本地 (local)</option>
          <option value="cloud">云端 (cloud)</option>
          <option value="disabled">暂不运行 (disabled)</option>
        </select>
      </div>
      <div style="display:flex; align-items:flex-end;">
        <button class="primary" id="btnAddOrSave" onclick="addAccount()">添加 / 保存修改</button>
      </div>
    </div>
  </div>

  <div class="card">
    <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:8px;">
      <h2 style="margin:0;">账号分配列表（勾选在本地或云端运行）</h2>
      <div style="display:flex; gap:8px; flex-wrap:wrap;">
        <button class="success" onclick="applyAndSync()">应用并同步启动（本地 + 云端）</button>
        <button class="primary" onclick="startAllLocal()">全部设为本地并启动</button>
        <button class="danger" onclick="stopAll()">一键全部停止</button>
        <button class="danger" onclick="stopRole('local')">停止本地</button>
        <button class="danger" onclick="stopRole('cloud')">停止云端</button>
      </div>
    </div>
    <table>
      <thead>
        <tr>
          <th>Account ID</th>
          <th>角色名</th>
          <th>在线状态</th>
          <th>密码环境变量</th>
          <th>运行位置（本地 / 云端 / 停用）</th>
          <th>操作</th>
        </tr>
      </thead>
      <tbody id="accountRows"></tbody>
    </table>
    <div id="msg"></div>
  </div>

  <div class="row">
    <div class="col card">
      <div style="display:flex; justify-content:space-between; align-items:center;">
        <strong>电脑本地节点 (local)</strong>
        <span id="localBadge" class="badge off">未运行</span>
      </div>
      <div id="localRes" style="font-size:12px; color:#94a3b8; margin-top:6px;">CPU: -- | 物理内存: -- | 私有内存: -- | 线程: --</div>
      <pre id="localLogs">暂无日志</pre>
    </div>
    <div class="col card">
      <div style="display:flex; justify-content:space-between; align-items:center;">
        <strong>云端节点 (cloud)</strong>
        <span id="cloudBadge" class="badge off">未连接</span>
      </div>
      <div id="cloudRes" style="font-size:12px; color:#94a3b8; margin-top:6px;">CPU: -- | 物理内存: -- | 私有内存: -- | 线程: --</div>
      <pre id="cloudLogs">暂无日志</pre>
    </div>
  </div>

  <script>
    let accounts = [];
    let savedSecretVars = new Set();
    let latestState = null;
    const msgEl = document.getElementById('msg');
    function showMsg(text, ok = true) {
      msgEl.textContent = text;
      msgEl.style.color = ok ? '#86efac' : '#fca5a5';
    }

    function getAccountBadge(acc) {
      if (!latestState || acc.target === 'disabled') return { text: 'Offline', cls: 'off' };
      const node = acc.target === 'cloud' ? latestState.cloudStatus : latestState.localStatus;
      if (!node || !node.reachable || !node.running) return { text: 'Offline', cls: 'off' };
      const states = node.accountStates || {};
      const st = states[acc.accountId] || states[acc.accountId.toLowerCase()];
      if (st === 'online') return { text: 'Online', cls: 'on' };
      if (st === 'reconnecting') return { text: 'Reconnecting', cls: 'warn' };
      if (st === 'connecting') return { text: 'Connecting...', cls: 'warn' };
      return { text: 'Offline', cls: 'off' };
    }

    function updateAccountBadges() {
      accounts.forEach((acc, idx) => {
        const el = document.getElementById('status_' + idx);
        if (!el) return;
        const b = getAccountBadge(acc);
        el.textContent = b.text;
        el.className = 'badge ' + b.cls;
      });
    }

    function renderAccounts() {
      const tbody = document.getElementById('accountRows');
      tbody.innerHTML = '';
      if (accounts.length === 0) {
        tbody.innerHTML = '<tr><td colspan="6" style="color:#94a3b8;">暂无账号，请在上方添加。</td></tr>';
        return;
      }
      accounts.forEach((acc, idx) => {
        const hasSecret = savedSecretVars.has(acc.passwordEnvironmentVariable);
        const secretBadge = hasSecret
          ? '<span class="badge on" style="margin-left:6px;">已保存</span>'
          : '<span class="badge err" style="margin-left:6px;">未设置</span>';
        const b = getAccountBadge(acc);
        const tr = document.createElement('tr');
        tr.innerHTML = `
          <td><code>${acc.accountId}</code></td>
          <td>${acc.firstName} ${acc.lastName}</td>
          <td><span id="status_${idx}" class="badge ${b.cls}">${b.text}</span></td>
          <td><code>${acc.passwordEnvironmentVariable}</code>${secretBadge}</td>
          <td>
            <label style="display:inline;margin-right:10px;"><input type="radio" style="width:auto;" name="t_${idx}" value="local" ${acc.target==='local'?'checked':''} onchange="accounts[${idx}].target='local'"> 本地</label>
            <label style="display:inline;margin-right:10px;"><input type="radio" style="width:auto;" name="t_${idx}" value="cloud" ${acc.target==='cloud'?'checked':''} onchange="accounts[${idx}].target='cloud'"> 云端</label>
            <label style="display:inline;"><input type="radio" style="width:auto;" name="t_${idx}" value="disabled" ${acc.target==='disabled'?'checked':''} onchange="accounts[${idx}].target='disabled'"> 停用</label>
          </td>
          <td style="white-space:nowrap;">
            <button class="success" style="padding:4px 9px;font-size:12px;" onclick="startOne(${idx})">启动</button>
            <button class="danger" style="padding:4px 9px;font-size:12px;" onclick="stopOne(${idx})">停止</button>
            <button class="primary" style="padding:4px 9px;font-size:12px;" onclick="editOne(${idx})">修改</button>
            <button class="ghost" style="padding:4px 9px;font-size:12px;" onclick="removeAccount(${idx})">移除</button>
          </td>
        `;
        tbody.appendChild(tr);
      });
    }

    async function addAccount() {
      const first = document.getElementById('newFirst').value.trim();
      const last = document.getElementById('newLast').value.trim();
      let id = document.getElementById('newId').value.trim();
      const pass = document.getElementById('newPass').value;
      const target = document.getElementById('newTarget').value;
      if (!first || !last) { showMsg('请填写 First Name 和 Last Name', false); return; }
      if (!id) {
        id = first.toLowerCase().replace(/[^a-z0-9]/g, '') || ('bot' + (accounts.length + 1));
      }
      const envName = 'SLBOT_' + id.toUpperCase().replace(/[^A-Z0-9]/g, '_') + '_PASSWORD';
      if (pass) {
        const res = await fetch('/api/account-secret', {
          method: 'POST',
          headers: {'Content-Type': 'application/json'},
          body: JSON.stringify({ envName, password: pass })
        });
        if (!res.ok) { showMsg('保存本地密码失败', false); return; }
        savedSecretVars.add(envName);
      }
      document.getElementById('newPass').value = '';
      document.getElementById('newId').value = '';
      const existing = accounts.findIndex(a => a.accountId.toLowerCase() === id.toLowerCase());
      const item = { accountId: id, firstName: first, lastName: last, passwordEnvironmentVariable: envName, allowedHostAvatarIds: [], enableInstantMessageNotifications: false, target };
      if (existing >= 0) accounts[existing] = item; else accounts.push(item);
      await fetch('/api/save-accounts', {
        method: 'POST',
        headers: {'Content-Type': 'application/json'},
        body: JSON.stringify({ accounts })
      });
      renderAccounts();
      showMsg('已保存账号 ' + id + ' 到本地配置' + (pass ? '（密码已写入 secrets/.env）' : '') + '。');
    }

    function editOne(idx) {
      const acc = accounts[idx];
      document.getElementById('newId').value = acc.accountId;
      document.getElementById('newFirst').value = acc.firstName;
      document.getElementById('newLast').value = acc.lastName;
      document.getElementById('newPass').value = '';
      document.getElementById('newPass').placeholder = '留空则保持原密码';
      document.getElementById('newTarget').value = acc.target === 'disabled' ? 'local' : acc.target;
      window.scrollTo({ top: 0, behavior: 'smooth' });
      document.getElementById('newFirst').focus();
      showMsg('正在修改账号 ' + acc.accountId + '：改完后点击「添加到列表」保存（密码留空则保留原密码）。');
    }

    async function removeAccount(idx) {
      accounts.splice(idx, 1);
      await fetch('/api/save-accounts', {
        method: 'POST',
        headers: {'Content-Type': 'application/json'},
        body: JSON.stringify({ accounts })
      });
      renderAccounts();
    }

    async function flushPendingEditIfAny() {
      const pendingId = document.getElementById('newId').value.trim();
      const pendingFirst = document.getElementById('newFirst').value.trim();
      const pendingLast = document.getElementById('newLast').value.trim();
      const pendingPass = document.getElementById('newPass').value;
      if (pendingId && pendingFirst && pendingLast && pendingPass) {
        await addAccount();
      }
    }

    async function startOne(idx) {
      await flushPendingEditIfAny();
      if (accounts[idx].target === 'disabled') {
        accounts[idx].target = 'local';
      }
      renderAccounts();
      showMsg('正在独立启动 ' + accounts[idx].accountId + '...');
      const res = await fetch('/api/start-one', {
        method: 'POST',
        headers: {'Content-Type': 'application/json'},
        body: JSON.stringify({ account: accounts[idx], accounts })
      });
      const data = await res.json();
      showMsg(data.message, data.ok);
      refreshState(false);
    }

    async function stopOne(idx) {
      accounts[idx].target = 'disabled';
      renderAccounts();
      showMsg('正在独立停止 ' + accounts[idx].accountId + '...');
      const res = await fetch('/api/stop-one', {
        method: 'POST',
        headers: {'Content-Type': 'application/json'},
        body: JSON.stringify({ accountId: accounts[idx].accountId, accounts })
      });
      const data = await res.json();
      showMsg(data.message, data.ok);
      refreshState(false);
    }

    async function saveCloudUrl() {
      const url = document.getElementById('cloudUrl').value.trim();
      const res = await fetch('/api/cloud-url', {
        method: 'POST',
        headers: {'Content-Type': 'application/json'},
        body: JSON.stringify({ cloudUrl: url })
      });
      const data = await res.json();
      showMsg(data.message, data.ok);
      refreshState(false);
    }

    async function applyAndSync() {
      await flushPendingEditIfAny();
      showMsg('正在停止旧端并同步启动本地与云端...');
      const res = await fetch('/api/apply', {
        method: 'POST',
        headers: {'Content-Type': 'application/json'},
        body: JSON.stringify({ accounts })
      });
      const data = await res.json();
      showMsg(data.message, data.ok);
      refreshState(false);
    }

    async function startAllLocal() {
      accounts.forEach(a => { if (a.target === 'disabled') a.target = 'local'; });
      renderAccounts();
      await applyAndSync();
    }

    async function stopAll() {
      showMsg('正在停止全部本地与云端账号...');
      const res = await fetch('/api/stop-all', { method: 'POST' });
      const data = await res.json();
      showMsg(data.message, data.ok);
      refreshState(false);
    }

    async function stopRole(role) {
      const res = await fetch('/api/stop-' + role, { method: 'POST' });
      const data = await res.json();
      showMsg(data.message, data.ok);
      refreshState(false);
    }

    function updateLogBox(id, logs) {
      const pre = document.getElementById(id);
      const atBottom = pre.scrollTop + pre.clientHeight >= pre.scrollHeight - 20;
      pre.textContent = logs || '暂无日志';
      if (atBottom) pre.scrollTop = pre.scrollHeight;
    }

    let initialized = false;
    async function refreshState(syncAccounts = true) {
      try {
        const res = await fetch('/api/state');
        const data = await res.json();
        latestState = data;
        if (!initialized && syncAccounts) {
          accounts = data.accounts || [];
          savedSecretVars = new Set(data.savedSecretVars || []);
          document.getElementById('cloudUrl').value = data.cloudUrl || '';
          renderAccounts();
          initialized = true;
        } else if (data.savedSecretVars) {
          const nextSet = new Set(data.savedSecretVars);
          if (nextSet.size !== savedSecretVars.size) {
            savedSecretVars = nextSet;
            renderAccounts();
          }
        }
        updateAccountBadges();
        function formatResources(r) {
          if (!r) return 'CPU: -- | 物理内存: -- | 私有内存: -- | 线程: --';
          return `CPU: ${r.cpuPercent}% | 物理内存: ${r.workingSetMiB} MiB | 私有内存: ${r.privateMiB} MiB | 线程: ${r.threads}`;
        }

        const lb = document.getElementById('localBadge');
        lb.textContent = data.localStatus.running ? ('运行中 (PID ' + data.localStatus.pid + ')') : '未运行';
        lb.className = 'badge ' + (data.localStatus.running ? 'on' : 'off');
        document.getElementById('localRes').textContent = formatResources(data.localStatus.resources);
        updateLogBox('localLogs', data.localStatus.logs);

        const cConn = document.getElementById('cloudConnBadge');
        const cb = document.getElementById('cloudBadge');
        if (!data.cloudUrl) {
          cConn.textContent = '未配置'; cConn.className = 'badge off';
          cb.textContent = '未配置'; cb.className = 'badge off';
          document.getElementById('cloudRes').textContent = formatResources(null);
          updateLogBox('cloudLogs', '未配置云端地址');
        } else if (!data.cloudStatus.reachable) {
          cConn.textContent = '连接失败'; cConn.className = 'badge err';
          cb.textContent = '离线'; cb.className = 'badge err';
          document.getElementById('cloudRes').textContent = formatResources(null);
          updateLogBox('cloudLogs', data.cloudStatus.error || '无法连接云端 Agent');
        } else {
          cConn.textContent = '已自动连接'; cConn.className = 'badge on';
          cb.textContent = data.cloudStatus.running ? ('运行中 (PID ' + data.cloudStatus.pid + ')') : '已连接(未运行)';
          cb.className = 'badge ' + (data.cloudStatus.running ? 'on' : 'off');
          document.getElementById('cloudRes').textContent = formatResources(data.cloudStatus.resources);
          updateLogBox('cloudLogs', data.cloudStatus.logs);
        }
      } catch (_) {}
    }
    setInterval(() => refreshState(false), 2500);
    refreshState(true);
  </script>
</body>
</html>
""";
}
