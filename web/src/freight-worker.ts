import { shippingCourses, type Sailing, type Water } from './freight-course'

declare const __SHIPPING_WATER__: Water

const sail = shippingCourses(__SHIPPING_WATER__)
self.onmessage = ({ data }: MessageEvent<{ revision: number; paths: [string, Sailing][] }>) => {
  postMessage({ revision: data.revision, courses: data.paths.map(([id, path]) => [id, sail(path)]) })
}
