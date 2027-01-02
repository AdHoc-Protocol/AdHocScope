// The references kept in this browser: what the list shows in one store, the records ( .adh bytes ) in another, so that a
// list of long records is read without them.

export interface Entry { id: number; name: string; made: number; seconds: number; edges: number }

let opening: Promise<IDBDatabase> | undefined;

function database(): Promise<IDBDatabase> {
    return opening ??= new Promise((resolve, reject) => {
        const request = indexedDB.open("adhocscope.references", 1);
        request.onupgradeneeded = () => {
            request.result.createObjectStore("entries", { keyPath: "id", autoIncrement: true });
            request.result.createObjectStore("records");
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => { opening = undefined; reject(request.error); };
    });
}

/** Runs `work` in one transaction of both stores; answers what its request gave once all of it is written. */
async function both<T>(mode: IDBTransactionMode, work: (entries: IDBObjectStore, records: IDBObjectStore) => IDBRequest<T>): Promise<T> {
    const db = await database();
    return new Promise((resolve, reject) => {
        const transaction = db.transaction(["entries", "records"], mode);
        const request = work(transaction.objectStore("entries"), transaction.objectStore("records"));
        transaction.oncomplete = () => resolve(request.result);
        transaction.onerror = transaction.onabort = () => reject(transaction.error);
    });
}

export const list = () => both<Entry[]>("readonly", entries => entries.getAll());

export function add(entry: Omit<Entry, "id">, record: Uint8Array): Promise<number> {
    return both<IDBValidKey>("readwrite", (entries, records) => {
        const request = entries.add(entry);
        request.onsuccess = () => records.put(record, request.result);
        return request;
    }) as Promise<number>;
}

export const read = (id: number) => both<Uint8Array | undefined>("readonly", (_, records) => records.get(id));
export const rename = (entry: Entry) => both("readwrite", entries => entries.put(entry));
export const remove = (id: number) => both("readwrite", (entries, records) => { records.delete(id); return entries.delete(id); });
