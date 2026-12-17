// IndexedDB keeps uploaded PDFs available after reloading the demo.
export async function accessCaseFile(mode, operation) {
  const db = await new Promise((resolve, reject) => {
    const open = indexedDB.open('soc4-case-files', 1)
    open.onupgradeneeded = () => open.result.createObjectStore('pdfs')
    open.onsuccess = () => resolve(open.result)
    open.onerror = () => reject(open.error)
  })

  try {
    return await new Promise((resolve, reject) => {
      const transaction = db.transaction('pdfs', mode)
      const request = operation(transaction.objectStore('pdfs'))
      transaction.oncomplete = () => resolve(request.result)
      transaction.onabort = () => reject(transaction.error)
    })
  } finally {
    db.close()
  }
}
