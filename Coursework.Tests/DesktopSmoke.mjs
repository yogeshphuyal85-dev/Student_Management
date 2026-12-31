// Run from the repository root after building the Debug Windows target.
// Each run owns an isolated SQLite file and WebView2 user-data folder.
import { spawn, execFileSync } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { existsSync, readFileSync, statSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { setTimeout as delay } from 'node:timers/promises'

const profile = randomUUID().replaceAll('-', '')
const folder = join(tmpdir(), 'Coursework-' + profile)
const file = join(folder, 'grades.db3')
const exe = resolve('Coursework/bin/Debug/net11.0-windows10.0.19041.0/win-x64/Coursework.exe')
let password = randomUUID()
let app, socket, seq = 0
const pending = new Map()
async function waitFor(fn, label) {
    for (let attempt = 0; attempt < 100; attempt++) {
        if (app.exitCode !== null) throw Error('Application exited')
        const result = await fn()
        if (result) return result
        await delay(140)
    }
    throw Error('Timed out at ' + label)
}
async function launch(run) {
    const web = join(folder, 'web' + run)
    app = spawn(exe, [], { stdio: 'ignore', env: {
        ...process.env, COURSEWORK_TEST_PROFILE: profile, WEBVIEW2_USER_DATA_FOLDER: web,
        WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: '--remote-debugging-port=0'
    }})
    const portFile = join(web, 'EBWebView', 'DevToolsActivePort')
    await waitFor(() => existsSync(portFile), 'test WebView')
    const port = Number(readFileSync(portFile, 'utf8').split('\n')[0])
    const target = await waitFor(async () => {
        const pages = await (await fetch('http://127.0.0.1:' + port + '/json/list')).json()
        return pages.find(p => p.type === 'page' && p.url.startsWith('https://0.0.0.'))
    }, 'Blazor page')
    socket = new WebSocket(target.webSocketDebuggerUrl)
    await new Promise(resolve => socket.onopen = resolve)
    socket.onmessage = event => {
        const reply = JSON.parse(event.data)
        pending.get(reply.id)?.(reply.result?.result?.value)
        pending.delete(reply.id)
    }
    await waitFor(() => existsSync(file) && statSync(file).size > 0, 'isolated database')
}
async function close() {
    socket?.close()
    if (app?.pid && app.exitCode === null) {
        execFileSync('powershell.exe', ['-NoProfile', '-Command',
            '(Get-Process -Id ' + app.pid + ').CloseMainWindow()'], {windowsHide:true})
        for (let i = 0; i < 40 && app.exitCode === null; i++) await delay(125)
        if (app.exitCode === null) throw Error('Close the test window manually')
    }
}
function evaluate(expression) {
    return new Promise(resolve => {
        const id = ++seq
        pending.set(id, resolve)
        socket.send(JSON.stringify({id,method:'Runtime.evaluate',params:{expression,returnByValue:true}}))
    })
}
const quote = JSON.stringify
const see = text => waitFor(() => evaluate('document.body.innerText.includes(' + quote(text) + ')'), text)
async function click(text, index = 0) {
    const item = '[...document.querySelectorAll("button,a")].filter(e=>e.innerText.trim()===' + quote(text) + ')[' + index + ']'
    await waitFor(() => evaluate('!!' + item), text)
    await evaluate(item + '.click()')
    await delay(240)
}
async function fill(label, value) {
    const control = '[...document.querySelectorAll("label")].find(e=>e.innerText.trim().startsWith(' + quote(label) + '))?.querySelector("input,select")'
    await waitFor(() => evaluate('!!' + control), label)
    await evaluate('{const c=' + control + '; c.value=' + quote(String(value)) + '; c.dispatchEvent(new Event("change",{bubbles:true}))}')
    await delay(95)
}
async function picture(color) {
    await evaluate(`{
        const canvas = document.createElement('canvas')
        canvas.width = canvas.height = 16
        const context = canvas.getContext('2d')
        context.fillStyle = ${quote(color)}
        context.fillRect(0,0,16,16)
        const bytes = Uint8Array.from(atob(canvas.toDataURL().split(',')[1]), c => c.charCodeAt(0))
        const files = new DataTransfer()
        files.items.add(new File([bytes], 'sample.png', {type:'image/png'}))
        const picker = document.querySelector('input[type=file]')
        picker.files = files.files
        picker.dispatchEvent(new Event('change',{bubbles:true}))
    }`)
    await see('Remove photo')
    await delay(350)
    return evaluate('document.querySelector("img").src')
}
async function group(section) {
    await click('New class')
    await fill('Programme','Computing')
    await fill('Academic year','2026')
    await fill('Section',section)
    await click('Use class')
    await see('Class selected')
}
async function login(action = 'Sign in') {
    await fill('Username','DemoTeacher')
    await fill('Password',password)
    await click(action)
    await see('Add student')
}
async function protectedRoute(expected) {
    await evaluate('history.pushState({}, "", "/subjects"); dispatchEvent(new PopStateEvent("popstate"))')
    await delay(300)
    await see(expected)
    if (await evaluate('!!document.querySelector("nav,select")')) throw Error('Protected view visible')
    await evaluate('history.back()')
    await delay(350)
    await see(expected)
    if (await evaluate('!!document.querySelector("nav,select")')) throw Error('Back exposed a protected view')
}
if (existsSync(folder)) throw Error('Test profile must be new')
try {
    await launch(1)
    await see('Create teacher account')
    await fill('Username','DemoTeacher')
    await fill('New password',password)
    await fill('Confirm new',password)
    await click('Create teacher account')
    await see('Save your recovery code')
    const originalCode = await evaluate('document.querySelector("output").textContent')
    if (!originalCode || originalCode.length !== 40) throw Error('Missing recovery code')
    await click('I saved my code · Continue to sign in')
    await protectedRoute('Sign in')
    await login()
    console.log('PASS setup, protected route and sign-in')
    await click('Add student')
    await group('A')
    await fill('Student number','DEMO01')
    await fill('Full name','Alex Example')
    const initialPhoto = await picture('navy')
    await click('Save student')
    await see('Student saved')
    await click('Edit student')
    await group('B')
    await click('Save student')
    await see('Section B')
    if (!initialPhoto || initialPhoto !== await evaluate('document.querySelector("img").src')) throw Error('Photo lost on transfer')
    await click('Edit student')
    if (initialPhoto === await picture('red')) throw Error('Photo replacement failed')
    await click('Save student')
    await click('Edit student')
    await click('Remove photo')
    await click('Save student')
    await see('Student saved')
    if (await evaluate('!!document.querySelector("img")')) throw Error('Photo not removed')
    console.log('PASS file input, preview, preserved photo, replacement and removal')
    await click('Deactivate')
    await click('Confirm Deactivate')
    await see('Inactive')
    await click('Reactivate')
    await click('Confirm Reactivate')
    await see('Active')
    console.log('PASS class, registration, transfer and status')
    await click('Subjects')
    await fill('Class group',2)
    await click('Add subject')
    await fill('Subject code','CS1')
    await fill('Title','Applied IT')
    await click('Save subject')
    await click('Assessments')
    for (const [name,marks,weight] of [['Project',80,40],['Exam',100,60]]) {
        await click('Add assessment')
        await fill('Assessment name',name)
        await fill('Maximum marks',marks)
        await fill('Weight',weight)
        await click('Save assessment')
        await see(name)
    }
    await see('Ready')
    await click('Edit',1)
    await fill('Weight',61)
    await click('Save assessment')
    await see('Only 60%')
    await fill('Weight',59)
    await click('Save assessment')
    await see('99% allocated')
    await click('Edit',1)
    await fill('Weight',60)
    await click('Save assessment')
    await see('100% allocated')
    console.log('PASS subjects, assessment editing, invalid input and totals')
    await click('Back to subjects')
    await click('Remove')
    await click('Confirm removal')
    await see('Remove the assessments')
    await click('Cancel')
    await click('Lock')
    await protectedRoute('Unlock')
    await login('Unlock')
    await click('Sign out')
    await protectedRoute('Sign in')
    await login()
    await click('Account')
    await fill('Current password',password)
    password = randomUUID()
    await fill('New password',password)
    await fill('Confirm new',password)
    await click('Change password')
    await see('Password changed')
    await login()
    await click('Sign out')
    await click('Forgot password?')
    await fill('Recovery code',originalCode)
    password = randomUUID()
    await fill('New password',password)
    await fill('Confirm new',password)
    await click('Reset password')
    await see('Save your recovery code')
    const replacement = await evaluate('document.querySelector("output").textContent')
    if (!replacement || replacement === originalCode) throw Error('Code rotation failed')
    await click('I saved my code · Continue to sign in')
    await click('Forgot password?')
    await fill('Recovery code',originalCode)
    const unused = randomUUID()
    await fill('New password',unused)
    await fill('Confirm new',unused)
    await click('Reset password')
    await see('Could not verify')
    await click('Back to sign in')
    await login()
    console.log('PASS back navigation, password change, recovery and reuse rejection')
    await close()
    await launch(2)
    await see('Sign in')
    await login()
    await see('DEMO01')
    await click('Subjects')
    await fill('Class group',2)
    await click('Assessments')
    await see('100% allocated')
    await see('Exam')
    console.log('PASS lock, re-authentication, logout and cold restart')
    for (let i = 0; i < 2; i++) {
        await click('Remove')
        await click('Confirm removal')
    }
    await see('No assessment components')
    await click('Back to subjects')
    await click('Remove')
    await click('Confirm removal')
    await see('This class has no subjects')
    console.log('PASS restricted deletion and confirmed removals')
} finally {
    await close()
}
